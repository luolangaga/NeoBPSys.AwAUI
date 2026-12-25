# SmartBP OCR 供应商依赖/分发核查

依据原版 neo-bpsys-wpf.SmartBp.Module.csproj、PaddleRuntimeManifestProvider.cs、PaddleCudaDependencies.json、RapidOcrModelManifest.json，以及 Windows 本机 NuGet 缓存的对应版本 .nuspec/许可证文件核对。不是声称原供应商无法运行，亦不把未验收的供应商显示为可用。当前 Tesseract 5.2.0 C API + Windows WGC 是真实已测、NativeAOT 路径。

| 原版项目依赖 | 精确依赖/许可证据 | 当前决策 |
|---|---|---|
| RapidOcrNet 4.2.0 | 本机包 Apache-2.0；Clipper2 2.0.0、Microsoft.ML.OnnxRuntime/Managed 1.29.0（本机 ORT LICENSE 为 MIT）、SkiaSharp 3.119.1；原 manifest 固定 RapidAI/RapidOCR v3.8.0 ModelScope 模型、det/cls/rec/dict SHA256（中/英 PP-OCRv5，日 PP-OCRv4） | 包存在，尚未实测它们的原生/托管 AOT 路径及各模型许可，不能仅从 wrapper 的 Apache-2.0 推断模型和全部 native 资产。 |
| Sdcb.PaddleOCR 3.3.1 | 本机包 Apache-2.0；OpenCvSharp4 4.11.0.20250507、Sdcb.PaddleInference 3.3.1、YamlDotNet 16.3.0 | 存在缓存，但未验证原生 P/Invoke/反射/裁剪对 NativeAOT 的完整兼容。OpenCvSharp WPF extension 不移入本宿主。 |
| Sdcb.PaddleOCR.Models.Online 3.3.1 | 本机包 Apache-2.0；Sdcb.PaddleOCR.Models.Shared 2.7.0.1、SharpCompress 0.48.1 | 原版在线模型缓存、完整性与许可尚未实测。 |
| Sdcb.PaddleInference.runtime.win64.mkl 3.3.1.70 | 本机包 Apache-2.0 metadata；本机 x64/native 9 个文件合计 294,030,400 bytes（约280.4 MiB） | CPU包存在，但其原生二进制所有第三方库声明（含MKL/运行时）及真实OCR NativeAOT 路径未验证。 |
| Paddle NVIDIA GPU Runtime 3.3.1.70 | 原版只精确匹配 SM 6.1/7.5/8.6/8.9（CUDA 11.8+cuDNN 8.9），SM 12.0（CUDA12.9+cuDNN9.10）；本机 NuGet 缓存仅发现 CPU MKL 包，未发现对应五 GPU 包 | 需要匹配 NVIDIA GPU、驱动、计算能力，并加载 nvcuda.dll、同版本 CUDA/cuDNN；不能对不支持的显卡静默启动。未检测到可验证的硬件数据（CIM未返回），因此不声称本机有或没有兼容GPU。 |
| CUDA 11.8 / cuDNN 8.9.6.50 | 原版清单 8 NVIDIA archive 合计 1,771,191,402 bytes（1.65 GiB），列 CUDA Runtime、cuBLAS、cuFFT、cuRAND、cuSOLVER、cuSPARSE、NVRTC、cuDNN SHA256 与DLL | 不下载/不捆绑，需明确组件许可及兼容性。 |
| CUDA 12.9 / cuDNN 9.10.2.21 | 原版清单 archive 合计 2,757,104,534 bytes（2.57 GiB） | 同上。 |
| NVIDIA runtime 许可 | 官方 CUDA EULA https://docs.nvidia.com/cuda/eula/index.html ，cuDNN EULA https://docs.nvidia.com/deeplearning/cudnn/latest/reference/eula.html ，CUDA 12.9 archive https://docs.nvidia.com/cuda/archive/12.9.0/pdf/EULA.pdf 。属于有特定可分发范围、限制与第三方声明的专有SDK，而非本项目的GPL/Apache许可自动覆盖。需按实际版本、DLL和厂商条款完成分发审查。 | 不擅自接受许可、下载巨量包、安装驱动或对外发布未经确认的可执行资产。 |
| OpenCvSharp4.Windows.Slim 4.13.0.20261107 | Apache-2.0，本机 .nuspec 明确传递 OpenCvSharp4.WpfExtensions 与 runtime.win.slim | 原可移植图像算法已改为纯灰度，本宿主不需 WPF 扩展。 |

下一步若恢复多引擎：独立可信 Native AOT OCR sidecar，静态供应商清单，原模型 SHA256 加实际许可清单，冷/热模型加载/切换/恢复测试，CPU 与 NVIDIA 对应设备真实测试；不影响已可用的本地 Tesseract OCR。当前包和 GPU 厂商许可不能作为已获发布授权。
