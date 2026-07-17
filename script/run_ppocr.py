from __future__ import annotations

import argparse
import json
import math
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

SCRIPT_DIR = Path(__file__).resolve().parent
MODEL_FILES = {
    "small": {
        "det": SCRIPT_DIR / "PP-OCRv6_small_det_onnx.onnx",
        "rec": SCRIPT_DIR / "pp_ocrv6_small_rec.onnx",
        "config": SCRIPT_DIR / "PP-OCRv6_small_rec_inference.yml",
    },
    "tiny": {
        "det": SCRIPT_DIR / "PP-OCRv6_tiny_det_onnx.onnx",
        "rec": SCRIPT_DIR / "pp_ocrv6_tiny_rec.onnx",
        "config": SCRIPT_DIR / "PP-OCRv6_tiny_rec_inference.yml",
    },
}


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Run full PP-OCR on one image with bundled models.")
    parser.add_argument("image", type=Path, help="Path to the input image.")
    parser.add_argument("--size", choices=["small", "tiny"], default="small", help="Bundled model size. Default: small")
    parser.add_argument("--det-limit-side-len", type=int, default=960, help="Detection resize upper bound before padding to a multiple of 32. Default: 960")
    parser.add_argument("--det-thresh", type=float, default=0.2, help="Detection score threshold. Default: 0.2")
    parser.add_argument("--det-min-area", type=int, default=16, help="Minimum positive area for one detected component. Default: 16")
    parser.add_argument("--det-unclip-ratio", type=float, default=1.4, help="Expand detected contours outward from their center. Default: 1.4")
    parser.add_argument("--height", type=int, default=48, help="Recognition model input height. Default: 48")
    parser.add_argument("--max-width", type=int, default=960, help="Recognition model maximum resized input width. Default: 960")
    parser.add_argument("--warmup", type=int, default=0, help="Warmup runs before timing. Default: 0")
    parser.add_argument("--runs", type=int, default=1, help="Timed runs. Default: 1")
    parser.add_argument("--compare-output", type=Path, help="Optional output path for a left-right comparison image.")
    parser.add_argument("--json-output", type=Path, help="Optional output path for JSON results.")
    return parser.parse_args()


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

    raise ValueError(f"character_dict not found in config: {path}")


def resize_to_multiple_of_32(width: int, height: int, limit_side_len: int) -> tuple[int, int]:
    max_side = max(width, height)
    ratio = 1.0 if max_side <= limit_side_len else limit_side_len / max_side
    resized_width = max(32, int(round(width * ratio / 32.0) * 32))
    resized_height = max(32, int(round(height * ratio / 32.0) * 32))
    return resized_width, resized_height


def preprocess_det(image: Image.Image, limit_side_len: int) -> tuple[np.ndarray, tuple[int, int]]:
    rgb_image = image.convert("RGB")
    original_size = rgb_image.size
    resized_width, resized_height = resize_to_multiple_of_32(rgb_image.width, rgb_image.height, limit_side_len)
    resized = rgb_image.resize((resized_width, resized_height), Image.Resampling.BICUBIC)

    array = np.asarray(resized).astype("float32") / 255.0
    mean = np.array([0.485, 0.456, 0.406], dtype="float32")
    std = np.array([0.229, 0.224, 0.225], dtype="float32")
    array = (array - mean) / std
    array = np.transpose(array, (2, 0, 1))
    return np.expand_dims(array, axis=0).astype("float32"), original_size


def preprocess_rec_image(image: Image.Image, input_height: int, max_width: int) -> np.ndarray:
    rgb_image = image.convert("RGB")
    width, height = rgb_image.size
    ratio = width / max(1, height)
    resized_width = min(max_width, max(1, int(math.ceil(input_height * ratio))))
    resized = rgb_image.resize((resized_width, input_height), Image.Resampling.BICUBIC)

    array = np.asarray(resized).astype("float32") / 255.0
    array = (array - 0.5) / 0.5
    array = np.transpose(array, (2, 0, 1))
    return np.expand_dims(array, axis=0).astype("float32")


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
    if len(points) != 4:
        raise ValueError(f"Expected 4 points for a quadrilateral, got {len(points)}")

    point_array = np.array(points, dtype=np.float32)
    sums = point_array.sum(axis=1)
    diffs = point_array[:, 0] - point_array[:, 1]

    top_left = tuple(point_array[np.argmin(sums)].tolist())
    bottom_right = tuple(point_array[np.argmax(sums)].tolist())
    top_right = tuple(point_array[np.argmax(diffs)].tolist())
    bottom_left = tuple(point_array[np.argmin(diffs)].tolist())
    return [top_left, top_right, bottom_right, bottom_left]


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

    return boundary_points


def clamp_and_round_points(points: list[tuple[float, float]], original_size: tuple[int, int]) -> list[tuple[int, int]]:
    return [
        (
            min(original_size[0], max(0, int(round(point_x)))),
            min(original_size[1], max(0, int(round(point_y)))),
        )
        for point_x, point_y in points
    ]


def detect_quads(score_map: np.ndarray, original_size: tuple[int, int], thresh: float, min_area: int, unclip_ratio: float) -> list[list[tuple[int, int]]]:
    mask = score_map >= thresh
    height, width = mask.shape
    visited = np.zeros_like(mask, dtype=bool)
    quads: list[list[tuple[int, int]]] = []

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
            if not boundary_points:
                continue
            hull = convex_hull(boundary_points)
            if not hull:
                continue
            quad = min_area_quad(expand_polygon(hull, unclip_ratio))
            quads.append(clamp_and_round_points(quad, original_size))

    return sorted(quads, key=lambda quad: (min(point[1] for point in quad), min(point[0] for point in quad)))


def solve_perspective_coeffs(src: list[tuple[float, float]], dst: list[tuple[float, float]]) -> list[float]:
    matrix_rows: list[list[float]] = []
    targets: list[float] = []
    for (src_x, src_y), (dst_x, dst_y) in zip(src, dst, strict=True):
        matrix_rows.append([dst_x, dst_y, 1.0, 0.0, 0.0, 0.0, -src_x * dst_x, -src_x * dst_y])
        matrix_rows.append([0.0, 0.0, 0.0, dst_x, dst_y, 1.0, -src_y * dst_x, -src_y * dst_y])
        targets.extend([src_x, src_y])
    coefficients = np.linalg.solve(np.array(matrix_rows, dtype=np.float64), np.array(targets, dtype=np.float64))
    return coefficients.tolist()


def crop_quad(image: Image.Image, quad: list[tuple[int, int]]) -> Image.Image:
    ordered = order_quad([(float(x_coord), float(y_coord)) for x_coord, y_coord in quad])
    top_width = math.dist(ordered[0], ordered[1])
    bottom_width = math.dist(ordered[3], ordered[2])
    left_height = math.dist(ordered[0], ordered[3])
    right_height = math.dist(ordered[1], ordered[2])
    crop_width = max(1, int(round(max(top_width, bottom_width))))
    crop_height = max(1, int(round(max(left_height, right_height))))
    destination = [
        (0.0, 0.0),
        (float(crop_width - 1), 0.0),
        (float(crop_width - 1), float(crop_height - 1)),
        (0.0, float(crop_height - 1)),
    ]
    coeffs = solve_perspective_coeffs(ordered, destination)
    cropped = image.convert("RGB").transform((crop_width, crop_height), Image.Transform.PERSPECTIVE, coeffs, Image.Resampling.BICUBIC)
    if crop_height > crop_width * 1.5:
        cropped = cropped.rotate(90, expand=True)
    return cropped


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


def recognize_crop(session: ort.InferenceSession, crop: Image.Image, characters: list[str], input_height: int, max_width: int) -> tuple[str, float]:
    input_meta = session.get_inputs()[0]
    output_meta = session.get_outputs()[0]
    tensor = preprocess_rec_image(crop, input_height, max_width)
    logits = session.run([output_meta.name], {input_meta.name: tensor})[0]
    class_count = logits.shape[-1]
    chars = list(characters)
    if len(chars) + 2 == class_count:
        chars.append(" ")
    return ctc_greedy_decode(logits, chars)


def load_label_font(size: int) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    candidates = (
        Path("C:/Windows/Fonts/msyh.ttc"),
        Path("C:/Windows/Fonts/simhei.ttf"),
        Path("/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc"),
        Path("/usr/share/fonts/truetype/noto/NotoSansCJK-Regular.ttc"),
        Path("/System/Library/Fonts/PingFang.ttc"),
    )
    for path in candidates:
        if path.exists():
            return ImageFont.truetype(str(path), size)
    return ImageFont.load_default()


def create_comparison_image(image: Image.Image, results: list[dict[str, object]]) -> Image.Image:
    source = image.convert("RGB")
    width, height = source.size
    board = Image.new("RGB", (width, height), "white")
    draw = ImageDraw.Draw(board)
    font = load_label_font(18)

    for index, item in enumerate(results, start=1):
        points = [tuple(point) for point in item["points"]]
        text = str(item["text"])
        score = float(item["score"])
        draw.polygon(points, outline="red", width=2)
        anchor_x = min(point[0] for point in points)
        anchor_y = max(0, min(point[1] for point in points) - 22)
        label = f"{index}. {text} ({score:.3f})"
        draw.text((anchor_x, anchor_y), label, fill="black", font=font)

    canvas = Image.new("RGB", (width * 2, height), "#f3f3f3")
    canvas.paste(source, (0, 0))
    canvas.paste(board, (width, 0))
    divider = ImageDraw.Draw(canvas)
    divider.line((width, 0, width, height), fill="#c0c0c0", width=2)
    return canvas


def run_full_ocr(args: argparse.Namespace) -> dict[str, object]:
    model_group = MODEL_FILES[args.size]
    missing = [path for path in model_group.values() if not path.exists()]
    if missing:
        missing_text = ", ".join(str(path) for path in missing)
        raise FileNotFoundError(f"Required model/config files not found: {missing_text}")

    image_path = args.image.resolve()
    if not image_path.exists():
        raise FileNotFoundError(f"Image not found: {image_path}")

    image = Image.open(image_path).convert("RGB")
    characters = load_characters_from_config(model_group["config"])
    det_session = ort.InferenceSession(str(model_group["det"]), providers=["CPUExecutionProvider"])
    rec_session = ort.InferenceSession(str(model_group["rec"]), providers=["CPUExecutionProvider"])

    det_input = det_session.get_inputs()[0]
    det_output = det_session.get_outputs()[0]
    det_tensor, original_size = preprocess_det(image, args.det_limit_side_len)

    for _ in range(max(0, args.warmup)):
        det_session.run([det_output.name], {det_input.name: det_tensor})

    run_count = max(1, args.runs)
    started_at = time.perf_counter()
    score_map = None
    results: list[dict[str, object]] = []
    for _ in range(run_count):
        score_map = det_session.run([det_output.name], {det_input.name: det_tensor})[0]
        if score_map.ndim != 4 or score_map.shape[1] != 1:
            raise ValueError(f"Expected detection output shape [N, 1, H, W], got {score_map.shape}")
        quads = detect_quads(score_map[0, 0], original_size, args.det_thresh, args.det_min_area, args.det_unclip_ratio)
        current_results: list[dict[str, object]] = []
        for quad in quads:
            crop = crop_quad(image, quad)
            text, confidence = recognize_crop(rec_session, crop, characters, args.height, args.max_width)
            if not text.strip():
                continue
            current_results.append({
                "points": [[int(x_coord), int(y_coord)] for x_coord, y_coord in quad],
                "text": text,
                "score": round(float(confidence), 4),
            })
        results = current_results
    elapsed_ms = (time.perf_counter() - started_at) * 1000

    payload: dict[str, object] = {
        "image": str(image_path),
        "model_size": args.size,
        "det_model": str(model_group["det"]),
        "rec_model": str(model_group["rec"]),
        "result_count": len(results),
        "avg_inference_ms": round(elapsed_ms / run_count, 2),
        "results": results,
    }

    if args.compare_output:
        compare_path = args.compare_output.resolve()
        create_comparison_image(image, results).save(compare_path)
        payload["compare_output"] = str(compare_path)

    if args.json_output:
        json_path = args.json_output.resolve()
        json_path.write_text(json.dumps(payload, ensure_ascii=False, indent=2), encoding="utf-8")
        payload["json_output"] = str(json_path)

    return payload


def main() -> int:
    args = parse_args()
    payload = run_full_ocr(args)
    print(json.dumps(payload, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
