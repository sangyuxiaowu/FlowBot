from __future__ import annotations

import argparse
import math
import sys
import time
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

try:
    import onnxruntime as ort
except Exception as exc:  # pragma: no cover - helper script diagnostics
    print(f"onnxruntime_import_error: {type(exc).__name__}: {exc}")
    print("Install with: python -m pip install onnxruntime pillow numpy")
    raise SystemExit(2)

DEFAULT_MODEL_PATH = Path(__file__).resolve().parents[1] / "src" / "FlowBot.App" / "Resources" / "Raw" / "inference.onnx"
DEFAULT_DICT_PATH = Path(__file__).with_name("ppocr_keys_v1.txt")
DEFAULT_CONFIG_PATH = Path(__file__).with_name("PP-OCRv6_small_rec_inference.yml")
MODEL_CONFIG_NAMES = {
    "tiny": "PP-OCRv6_tiny_rec_inference.yml",
    "small": "PP-OCRv6_small_rec_inference.yml",
}
DEFAULT_TEST_IMAGE = Path(__file__).with_name("ppocr_test.png")
DEFAULT_DET_IMAGE = Path(__file__).with_name("test.png")


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Run PP-OCR ONNX model on one image.")
    parser.add_argument("image", nargs="?", type=Path, help="Path to an image. If omitted, a local test image is generated or reused.")
    parser.add_argument("--model", type=Path, default=DEFAULT_MODEL_PATH, help=f"ONNX model path. Default: {DEFAULT_MODEL_PATH}")
    parser.add_argument("--task", choices=["auto", "rec", "det"], default="auto", help="Model task. Default: auto")
    parser.add_argument("--config", type=Path, help="PaddleOCR recognition inference.yml path. If omitted, the script tries local files next to this script/model.")
    parser.add_argument("--dict", dest="dict_path", type=Path, default=DEFAULT_DICT_PATH, help=f"Recognition dictionary path. Used only when config does not embed characters. Default: {DEFAULT_DICT_PATH}")
    parser.add_argument("--height", type=int, default=48, help="Model input height. Default: 48")
    parser.add_argument("--max-width", type=int, default=960, help="Maximum resized input width. Default: 960")
    parser.add_argument("--det-limit-side-len", type=int, default=960, help="Detection resize upper bound before padding to a multiple of 32. Default: 960")
    parser.add_argument("--det-thresh", type=float, default=0.2, help="Detection score threshold. Default: 0.2")
    parser.add_argument("--det-min-area", type=int, default=16, help="Minimum positive area for one detected component. Default: 16")
    parser.add_argument("--det-shape", choices=["quad", "poly"], default="quad", help="Detection output shape. Default: quad")
    parser.add_argument("--det-unclip-ratio", type=float, default=1.4, help="Expand detected contours outward from their center, similar to DB unclip. Default: 1.4")
    parser.add_argument("--save-det-overlay", type=Path, help="Optional path to save a detection overlay image.")
    parser.add_argument("--warmup", type=int, default=3, help="Warmup inference runs before timing. Default: 3")
    parser.add_argument("--runs", type=int, default=1, help="Timed inference runs. Use a larger value for benchmarking. Default: 1")
    parser.add_argument("--text", default="FlowBot 123", help="Text used when generating the default test image.")
    return parser.parse_args()


def ensure_test_image(path: Path, text: str) -> Path:
    if path.exists():
        return path

    width, height = 420, 96
    image = Image.new("RGB", (width, height), "white")
    draw = ImageDraw.Draw(image)
    try:
        font = ImageFont.truetype("arial.ttf", 42)
    except OSError:
        font = ImageFont.load_default()
    text_box = draw.textbbox((0, 0), text, font=font)
    text_width = text_box[2] - text_box[0]
    text_height = text_box[3] - text_box[1]
    draw.text(((width - text_width) // 2, (height - text_height) // 2 - 4), text, fill="black", font=font)
    image.save(path)
    return path


def ensure_config(config_path: Path | None, model_path: Path) -> Path | None:
    candidates = []
    if config_path is not None:
        candidates.append(config_path)

    model_name = model_path.name.lower()
    candidates.extend(
        Path(__file__).with_name(config_name)
        for key, config_name in MODEL_CONFIG_NAMES.items()
        if key in model_name
    )
    candidates.extend([
        model_path.with_name("inference.yml"),
        DEFAULT_CONFIG_PATH,
    ])

    for candidate in candidates:
        if candidate.exists():
            return candidate
    return None


def parse_yaml_scalar(value: str) -> str:
    value = value.strip()
    if value == "''''":
        return "'"
    if (value.startswith("'") and value.endswith("'")) or (value.startswith('"') and value.endswith('"')):
        return value[1:-1]
    return value


def load_characters_from_config(path: Path) -> list[str]:
    lines = path.read_text(encoding="utf-8").splitlines()
    for index, line in enumerate(lines):
        if line.strip() != "character_dict:":
            continue

        base_indent = len(line) - len(line.lstrip())
        characters: list[str] = []
        for item_line in lines[index + 1:]:
            if not item_line.strip():
                continue

            indent = len(item_line) - len(item_line.lstrip())
            if indent < base_indent:
                break

            stripped = item_line.strip()
            if not stripped.startswith("-"):
                continue
            characters.append(parse_yaml_scalar(stripped[1:]))

        if characters:
            return characters

    return []


def ensure_dict(path: Path) -> list[str]:
    if not path.exists():
        raise FileNotFoundError(f"Dictionary not found: {path}. Please download it manually and pass --dict.")

    return path.read_text(encoding="utf-8").splitlines()


def infer_task(task: str, model_path: Path) -> str:
    if task != "auto":
        return task

    model_name = model_path.name.lower()
    if "_det" in model_name or "det_onnx" in model_name:
        return "det"
    return "rec"


def preprocess(image_path: Path, input_height: int, max_width: int) -> np.ndarray:
    image = Image.open(image_path).convert("RGB")
    width, height = image.size
    ratio = width / max(1, height)
    resized_width = min(max_width, max(1, int(math.ceil(input_height * ratio))))
    image = image.resize((resized_width, input_height), Image.Resampling.BICUBIC)

    array = np.asarray(image).astype("float32") / 255.0
    array = (array - 0.5) / 0.5
    array = np.transpose(array, (2, 0, 1))
    return np.expand_dims(array, axis=0).astype("float32")


def resize_to_multiple_of_32(width: int, height: int, limit_side_len: int) -> tuple[int, int]:
    max_side = max(width, height)
    ratio = 1.0 if max_side <= limit_side_len else limit_side_len / max_side
    resized_width = max(32, int(round(width * ratio / 32.0) * 32))
    resized_height = max(32, int(round(height * ratio / 32.0) * 32))
    return resized_width, resized_height


def preprocess_det(image_path: Path, limit_side_len: int) -> tuple[np.ndarray, tuple[int, int]]:
    image = Image.open(image_path).convert("RGB")
    original_size = image.size
    resized_width, resized_height = resize_to_multiple_of_32(image.width, image.height, limit_side_len)
    image = image.resize((resized_width, resized_height), Image.Resampling.BICUBIC)

    array = np.asarray(image).astype("float32") / 255.0
    mean = np.array([0.485, 0.456, 0.406], dtype="float32")
    std = np.array([0.229, 0.224, 0.225], dtype="float32")
    array = (array - mean) / std
    array = np.transpose(array, (2, 0, 1))
    return np.expand_dims(array, axis=0).astype("float32"), original_size


def ctc_greedy_decode(logits: np.ndarray, characters: list[str]) -> tuple[str, float]:
    if logits.ndim != 3:
        raise ValueError(f"Expected output shape [N, T, C], got {logits.shape}")

    sequence = logits[0]
    indices = sequence.argmax(axis=1)
    scores = sequence.max(axis=1)
    blank_index = 0
    last_index = blank_index
    result: list[str] = []
    result_scores: list[float] = []

    for index, score in zip(indices, scores, strict=False):
        index = int(index)
        if index != blank_index and index != last_index:
            char_index = index - 1
            if 0 <= char_index < len(characters):
                result.append(characters[char_index])
                result_scores.append(float(score))
            else:
                result.append(f"<#{index}>")
                result_scores.append(float(score))
        last_index = index

    confidence = sum(result_scores) / len(result_scores) if result_scores else 0.0
    return "".join(result), confidence


def cross_product(origin: tuple[float, float], point_a: tuple[float, float], point_b: tuple[float, float]) -> float:
    return (point_a[0] - origin[0]) * (point_b[1] - origin[1]) - (point_a[1] - origin[1]) * (point_b[0] - origin[0])


def convex_hull(points: list[tuple[float, float]]) -> list[tuple[float, float]]:
    unique_points = sorted(set(points))
    if len(unique_points) <= 1:
        return unique_points

    lower: list[tuple[float, float]] = []
    for point in unique_points:
        while len(lower) >= 2 and cross_product(lower[-2], lower[-1], point) <= 0:
            lower.pop()
        lower.append(point)

    upper: list[tuple[float, float]] = []
    for point in reversed(unique_points):
        while len(upper) >= 2 and cross_product(upper[-2], upper[-1], point) <= 0:
            upper.pop()
        upper.append(point)

    return lower[:-1] + upper[:-1]


def polygon_area(points: list[tuple[float, float]]) -> float:
    area = 0.0
    for index, point in enumerate(points):
        next_point = points[(index + 1) % len(points)]
        area += point[0] * next_point[1] - next_point[0] * point[1]
    return area / 2.0


def order_quad(points: list[tuple[float, float]]) -> list[tuple[float, float]]:
    center_x = sum(point[0] for point in points) / len(points)
    center_y = sum(point[1] for point in points) / len(points)
    ordered = sorted(points, key=lambda point: math.atan2(point[1] - center_y, point[0] - center_x))
    start_index = min(range(len(ordered)), key=lambda idx: (ordered[idx][1], ordered[idx][0]))
    ordered = ordered[start_index:] + ordered[:start_index]
    if polygon_area(ordered) > 0:
        ordered = [ordered[0]] + list(reversed(ordered[1:]))
    return ordered


def order_polygon(points: list[tuple[float, float]]) -> list[tuple[float, float]]:
    center_x = sum(point[0] for point in points) / len(points)
    center_y = sum(point[1] for point in points) / len(points)
    ordered = sorted(points, key=lambda point: math.atan2(point[1] - center_y, point[0] - center_x))
    start_index = min(range(len(ordered)), key=lambda idx: (ordered[idx][1], ordered[idx][0]))
    ordered = ordered[start_index:] + ordered[:start_index]
    if polygon_area(ordered) > 0:
        ordered.reverse()
        start_index = min(range(len(ordered)), key=lambda idx: (ordered[idx][1], ordered[idx][0]))
        ordered = ordered[start_index:] + ordered[:start_index]
    return ordered


def min_area_quad(points: list[tuple[float, float]]) -> list[tuple[float, float]]:
    if len(points) == 1:
        x_coord, y_coord = points[0]
        return [(x_coord, y_coord)] * 4
    if len(points) == 2:
        point_a, point_b = points
        return [point_a, point_b, point_b, point_a]

    hull = convex_hull(points)
    if len(hull) <= 2:
        return min_area_quad(hull)

    point_array = np.array(hull, dtype=np.float32)
    best_area = None
    best_quad: list[tuple[float, float]] | None = None

    for index in range(len(point_array)):
        start_point = point_array[index]
        end_point = point_array[(index + 1) % len(point_array)]
        edge = end_point - start_point
        edge_length = float(np.linalg.norm(edge))
        if edge_length == 0.0:
            continue

        axis_x = edge / edge_length
        axis_y = np.array([-axis_x[1], axis_x[0]], dtype=np.float32)
        projections_x = point_array @ axis_x
        projections_y = point_array @ axis_y
        min_x = float(projections_x.min())
        max_x = float(projections_x.max())
        min_y = float(projections_y.min())
        max_y = float(projections_y.max())
        area = (max_x - min_x) * (max_y - min_y)

        if best_area is None or area < best_area:
            corner_vectors = [
                axis_x * min_x + axis_y * min_y,
                axis_x * max_x + axis_y * min_y,
                axis_x * max_x + axis_y * max_y,
                axis_x * min_x + axis_y * max_y,
            ]
            best_area = area
            best_quad = [(float(vector[0]), float(vector[1])) for vector in corner_vectors]

    if best_quad is None:
        raise RuntimeError("Failed to compute minimum-area quadrilateral.")
    return order_quad(best_quad)


def remove_collinear_points(points: list[tuple[float, float]], epsilon: float = 1.0) -> list[tuple[float, float]]:
    if len(points) <= 3:
        return points

    simplified: list[tuple[float, float]] = []
    count = len(points)
    for index, point in enumerate(points):
        prev_point = points[(index - 1) % count]
        next_point = points[(index + 1) % count]
        area = abs(cross_product(prev_point, point, next_point))
        if area > epsilon:
            simplified.append(point)

    return simplified or points


def expand_polygon(points: list[tuple[float, float]], ratio: float) -> list[tuple[float, float]]:
    if ratio <= 1.0:
        return points

    center_x = sum(point[0] for point in points) / len(points)
    center_y = sum(point[1] for point in points) / len(points)
    expanded: list[tuple[float, float]] = []
    for point_x, point_y in points:
        vector_x = point_x - center_x
        vector_y = point_y - center_y
        expanded.append((center_x + vector_x * ratio, center_y + vector_y * ratio))
    return expanded


def scale_component_to_points(component_pixels: list[tuple[int, int]], original_size: tuple[int, int], mask_size: tuple[int, int]) -> list[tuple[float, float]]:
    mask_height, mask_width = mask_size
    scale_x = original_size[0] / mask_width
    scale_y = original_size[1] / mask_height
    points: list[tuple[float, float]] = []
    for row, col in component_pixels:
        left = col * scale_x
        top = row * scale_y
        right = (col + 1) * scale_x
        bottom = (row + 1) * scale_y
        points.extend([
            (left, top),
            (right, top),
            (right, bottom),
            (left, bottom),
        ])
    return points


def extract_boundary_points(component_pixels: list[tuple[int, int]], original_size: tuple[int, int], mask_size: tuple[int, int]) -> list[tuple[float, float]]:
    pixel_set = set(component_pixels)
    mask_height, mask_width = mask_size
    scale_x = original_size[0] / mask_width
    scale_y = original_size[1] / mask_height
    boundary_points: list[tuple[float, float]] = []

    for row, col in component_pixels:
        left = col * scale_x
        top = row * scale_y
        right = (col + 1) * scale_x
        bottom = (row + 1) * scale_y

        if (row - 1, col) not in pixel_set:
            boundary_points.extend([(left, top), (right, top)])
        if (row + 1, col) not in pixel_set:
            boundary_points.extend([(left, bottom), (right, bottom)])
        if (row, col - 1) not in pixel_set:
            boundary_points.extend([(left, top), (left, bottom)])
        if (row, col + 1) not in pixel_set:
            boundary_points.extend([(right, top), (right, bottom)])

    if not boundary_points:
        boundary_points = scale_component_to_points(component_pixels, original_size, mask_size)
    return boundary_points


def clamp_and_round_points(points: list[tuple[float, float]], original_size: tuple[int, int]) -> list[tuple[int, int]]:
    return [
        (
            min(original_size[0], max(0, int(round(point_x)))),
            min(original_size[1], max(0, int(round(point_y)))),
        )
        for point_x, point_y in points
    ]


def extract_shapes_from_mask(mask: np.ndarray, original_size: tuple[int, int], min_area: int, shape: str, unclip_ratio: float) -> list[list[tuple[int, int]]]:
    height, width = mask.shape
    visited = np.zeros_like(mask, dtype=bool)
    shapes: list[list[tuple[int, int]]] = []

    for row in range(height):
        for col in range(width):
            if not mask[row, col] or visited[row, col]:
                continue

            stack = [(row, col)]
            visited[row, col] = True
            area = 0
            component_pixels: list[tuple[int, int]] = []

            while stack:
                current_row, current_col = stack.pop()
                area += 1
                component_pixels.append((current_row, current_col))

                for delta_row, delta_col in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    next_row = current_row + delta_row
                    next_col = current_col + delta_col
                    if 0 <= next_row < height and 0 <= next_col < width and mask[next_row, next_col] and not visited[next_row, next_col]:
                        visited[next_row, next_col] = True
                        stack.append((next_row, next_col))

            if area < min_area:
                continue

            boundary_points = extract_boundary_points(component_pixels, original_size, (height, width))
            hull = convex_hull(boundary_points)
            if not hull:
                continue

            if shape == "poly":
                polygon = order_polygon(expand_polygon(remove_collinear_points(hull), unclip_ratio))
                shapes.append(clamp_and_round_points(polygon, original_size))
            else:
                quad = min_area_quad(expand_polygon(hull, unclip_ratio))
                shapes.append(clamp_and_round_points(quad, original_size))

    return shapes


def save_detection_overlay(image_path: Path, output_path: Path, shapes: list[list[tuple[int, int]]]) -> None:
    image = Image.open(image_path).convert("RGB")
    draw = ImageDraw.Draw(image)
    for polygon in shapes:
        draw.polygon(polygon, outline="red", width=2)
    image.save(output_path)


def run_recognition(args: argparse.Namespace, model_path: Path, image_path: Path) -> int:
    dict_path = args.dict_path.resolve()
    config_path = ensure_config(args.config.resolve() if args.config else None, model_path)
    if config_path is None:
        print("Recognition config not found. Please manually download the matching inference.yml and pass --config.")
        return 1

    characters = load_characters_from_config(config_path)
    if characters:
        print(f"Loaded {len(characters)} characters from config: {config_path.resolve()}")
    else:
        characters = ensure_dict(dict_path)

    session = ort.InferenceSession(str(model_path), providers=["CPUExecutionProvider"])
    input_meta = session.get_inputs()[0]
    output_meta = session.get_outputs()[0]
    tensor = preprocess(image_path, args.height, args.max_width)
    for _ in range(max(0, args.warmup)):
        session.run([output_meta.name], {input_meta.name: tensor})

    run_count = max(1, args.runs)
    started_at = time.perf_counter()
    logits = None
    for _ in range(run_count):
        logits = session.run([output_meta.name], {input_meta.name: tensor})[0]
    elapsed_ms = (time.perf_counter() - started_at) * 1000
    if logits is None:
        raise RuntimeError("Inference produced no output.")

    class_count = logits.shape[-1]
    if len(characters) + 2 == class_count:
        characters.append(" ")

    expected_class_count = len(characters) + 1
    if expected_class_count != class_count:
        print(f"warning: dictionary classes ({expected_class_count}) != model output classes ({class_count}); pass the matching PP-OCRv6 dict with --dict.")

    text, confidence = ctc_greedy_decode(logits, characters)
    print(f"task: rec")
    print(f"model: {model_path}")
    print(f"image: {image_path}")
    print(f"input: {input_meta.name} {tensor.shape}")
    print(f"output: {output_meta.name} {logits.shape}")
    print(f"text: {text}")
    print(f"confidence: {confidence:.4f}")
    print(f"avg_inference_ms: {elapsed_ms / run_count:.2f}")
    return 0


def run_detection(args: argparse.Namespace, model_path: Path, image_path: Path) -> int:
    session = ort.InferenceSession(str(model_path), providers=["CPUExecutionProvider"])
    input_meta = session.get_inputs()[0]
    output_meta = session.get_outputs()[0]
    tensor, original_size = preprocess_det(image_path, args.det_limit_side_len)
    for _ in range(max(0, args.warmup)):
        session.run([output_meta.name], {input_meta.name: tensor})

    run_count = max(1, args.runs)
    started_at = time.perf_counter()
    score_map = None
    for _ in range(run_count):
        score_map = session.run([output_meta.name], {input_meta.name: tensor})[0]
    elapsed_ms = (time.perf_counter() - started_at) * 1000
    if score_map is None:
        raise RuntimeError("Inference produced no output.")
    if score_map.ndim != 4 or score_map.shape[1] != 1:
        raise ValueError(f"Expected detection output shape [N, 1, H, W], got {score_map.shape}")

    scores = score_map[0, 0]
    mask = scores >= args.det_thresh
    shapes = extract_shapes_from_mask(mask, original_size, args.det_min_area, args.det_shape, args.det_unclip_ratio)
    if args.save_det_overlay:
        save_detection_overlay(image_path, args.save_det_overlay.resolve(), shapes)

    print("task: det")
    print(f"model: {model_path}")
    print(f"image: {image_path}")
    print(f"input: {input_meta.name} {tensor.shape}")
    print(f"output: {output_meta.name} {score_map.shape}")
    print(f"score_min: {float(scores.min()):.4f}")
    print(f"score_max: {float(scores.max()):.4f}")
    print(f"score_mean: {float(scores.mean()):.4f}")
    print(f"positive_pixels: {int(mask.sum())}")
    print(f"det_shape: {args.det_shape}")
    print(f"shapes: {len(shapes)}")
    for index, polygon in enumerate(shapes, start=1):
        print(f"shape_{index}: {polygon}")
    if args.save_det_overlay:
        print(f"overlay: {args.save_det_overlay.resolve()}")
    print(f"avg_inference_ms: {elapsed_ms / run_count:.2f}")
    return 0


def main() -> int:
    args = parse_args()
    model_path = args.model.resolve()
    task = infer_task(args.task, model_path)
    default_image = DEFAULT_DET_IMAGE if task == "det" else ensure_test_image(DEFAULT_TEST_IMAGE, args.text)
    image_path = (args.image or default_image).resolve()

    if not model_path.exists():
        print(f"Model not found: {model_path}")
        return 1
    if not image_path.exists():
        print(f"Image not found: {image_path}")
        return 1

    if task == "det":
        return run_detection(args, model_path, image_path)
    return run_recognition(args, model_path, image_path)


if __name__ == "__main__":
    raise SystemExit(main())
