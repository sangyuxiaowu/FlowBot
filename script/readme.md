# PP-OCR 本地测试

脚本 [script/test_ppocr_rec.py](script/test_ppocr_rec.py) 不再自动下载任何模型、配置或字典文件，缺什么就直接报错，需要手工下载后放到当前目录。

## 下载地址

https://www.modelscope.cn/models/PaddlePaddle/PP-OCRv6_small_rec_onnx
https://www.modelscope.cn/models/PaddlePaddle/PP-OCRv6_small_det_onnx
https://www.modelscope.cn/models/PaddlePaddle/PP-OCRv6_tiny_rec_onnx
https://www.modelscope.cn/models/PaddlePaddle/PP-OCRv6_tiny_det_onnx

## 当前目录建议保留的文件

- `pp_ocrv6_small_rec.onnx`
- `pp_ocrv6_tiny_rec.onnx`
- `PP-OCRv6_small_det_onnx.onnx`
- `PP-OCRv6_tiny_det_onnx.onnx`
- `PP-OCRv6_small_rec_inference.yml`
- `PP-OCRv6_tiny_rec_inference.yml`
- `test.png`

如果后续某个识别模型没有内嵌 `character_dict`，再额外手工下载字典文件并通过 `--dict` 指定。

## 用法

完整 OCR 成品脚本：

```powershell
python script/run_ppocr.py script/test.png
python script/run_ppocr.py script/test.png --size tiny
python script/run_ppocr.py script/test.png --compare-output script/run_ppocr_compare.png --json-output script/run_ppocr_result.json
```

说明：

- `run_ppocr.py` 默认使用 `small` 模型组
- `--size tiny` 可切换到 `tiny` 模型组
- 只需要传入图片路径，脚本会自动加载当前目录里的 det/rec 模型和 rec 配置
- `--compare-output` 会生成左右对照图：左侧原图，右侧白板框和识别文字
- `--json-output` 会把 `points + text + score` 结果输出成 JSON 文件

识别模型：

```powershell
python script/test_ppocr_rec.py script/test.png --model script/pp_ocrv6_small_rec.onnx
python script/test_ppocr_rec.py script/test.png --model script/pp_ocrv6_tiny_rec.onnx
```

检测模型：

```powershell
python script/test_ppocr_rec.py script/test.png --model script/PP-OCRv6_small_det_onnx.onnx --save-det-overlay script/det_overlay.png
python script/test_ppocr_rec.py script/test.png --model script/PP-OCRv6_tiny_det_onnx.onnx
python script/test_ppocr_rec.py script/test.png --model script/PP-OCRv6_small_det_onnx.onnx --det-shape poly --save-det-overlay script/det_overlay_poly.png
```

`--task` 默认是 `auto`，会根据模型名自动判断 `rec` 或 `det`。如需手动指定，可传 `--task rec` 或 `--task det`。

检测后处理现在支持两种输出：

- `--det-shape quad`：输出更接近 PaddleOCR DB 后处理的四点框
- `--det-shape poly`：输出基于轮廓的多边形，通常比四点框更贴近文字边界

常用检测参数：

- `--det-thresh`：前景阈值
- `--det-min-area`：最小连通域面积
- `--det-unclip-ratio`：轮廓外扩比例，效果类似 PaddleOCR 的 unclip

# 外部远程编辑代理

如果你希望在电脑上直接改远程编辑页，而不每次都重新打包 APK，可以启动本地代理服务：

```powershell
python script/remote_editor_proxy.py --upstream http://192.168.31.9:8787
```

常用参数：

- `--upstream`：必填，手机端 FlowBot 远程服务地址
- `--host`：本地监听地址，默认 `127.0.0.1`
- `--port`：本地监听端口，默认 `8790`
- `--editor-root`：本地外部页面目录，默认 `src/FlowBot.App/Resources/Raw`

启动后，用浏览器打开本地地址，例如：

```powershell
http://127.0.0.1:8790/
```

说明：

- 页面、CSS、JS 都从电脑本地读取，改完刷新浏览器即可生效
- `/api/*`、`/logs.html` 和日志图片请求会自动转发到 `--upstream`
- 这样可以单独迭代外部编辑器，而不需要为页面改动重新打包 APK

