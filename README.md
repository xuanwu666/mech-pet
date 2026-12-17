# MechPet

基于 Windows Direct3D 11 与透明分层窗口（`UpdateLayeredWindow`）构建的 3D 机甲桌面宠物，支持实时物理交互、飞鼠滑翔翼膜、自定义护目镜 HUD 以及系统音频实时踩点律动。

## 预览

![护目镜与外观渲染检查](renders/goggles_check.png)

![飞鼠翼膜展开与可选彩带状态](renders/wing_glide_states.png)

![表情系统一览](renders/expressions_v2.png)

## 核心特性

- **原生 Direct3D 11 透明渲染**：无边框置顶透明窗口，支持 Per-Monitor V2 高 DPI 缩放，内嵌 `.glb` 模型与 HLSL 着色器，可发布为单文件独立可执行程序。
- **可自定义外观与隐藏 HUD**：
  - 额头一体化赛博护目镜，镜片带随视角变化的动态高光。
  - 右键菜单「装饰」子菜单支持独立开关 **彩带**（默认关闭）、**翼膜**（默认开启）、**护目镜**（默认开启）。
  - 鼠标悬停在桌宠主体上超过 1 秒后，右侧镜片右下角渐显 `XW` 标识，面部显示屏右上角渐显 5 格能量条。
- **表情与待机动画**：
  - 内置 10 种表情（默认、开心、惊讶、晕、睡觉、好奇、得意、闪亮星芒、鼓劲冲刺、慵懒半眯）及左右边缘探头专属表情。
  - 5 套自主待机轨迹循环切换，带平滑过渡与自然眨眼；无交互 90 秒后自动进入休眠（播放音乐时保持唤醒）。
- **物理与交互**：
  - **拖拽与惯性抛飞**：左键拖动并甩出后按真实物理轨迹滑行，以模型视觉边缘为边界触发弹性反弹。
  - **飞鼠翼膜滑翔**：向下拖动或下落滑翔时自动展开侧翼膜，停止后带短延迟平滑收起。
  - **边缘躲猫猫**：拖动至屏幕左右边缘（鼠标距边缘 16 px 内）松手，或抛向左右边缘时触发贴边探头；点击即可回到桌面。
  - **激光追逐**：右键开启「激光追逐」，或随时按住 `Alt + 鼠标中键` 引导桌宠追逐光标。
  - **摇晃互动**：按住快速左右晃动会触发眩晕反应。
- **实时音乐律动**：
  - 使用 `NAudio.Wasapi`（WASAPI Loopback）在后台线程采集默认音频输出设备的 32-bit Float PCM 流，自动跟踪默认设备切换。
  - 使用 `FftSharp` 进行 2048 点 Hann 窗 FFT，提取 `40–150 Hz` 低频正向频谱通量识别底鼓，结合 6.5 秒自相关 BPM 估计（`75–150 BPM`）与锁相环（PLL）连续节拍相位驱动平滑舞步。
- **桌面友好选项**：
  - 支持全息小时钟显示、5 档透明度（`100%` / `80%` / `60%` / `40%` / `25%`）、全屏应用检测自动半透明并开启鼠标穿透。
  - 支持 3 档窗口尺寸（`小 260` / `中 330` / `大 420`）与注册表开机自启（`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`）。

## 交互说明

| 操作 | 效果 |
| --- | --- |
| 左键单击 | 切换互动表情；贴边躲猫猫状态下点击返回桌面 |
| 左键拖拽 / 甩出 | 自由移动、抛飞反弹、下落展开翼膜、拖至屏幕左右边缘触发躲猫猫 |
| 按住快速左右晃动 | 触发眩晕表情 |
| 鼠标悬停 1 秒 | 渐显护目镜 `XW` 标识与显示屏 5 格能量条 |
| `Alt + 鼠标中键` | 临时触发激光追逐光标 |
| 右键单击 | 打开功能与装饰设置菜单 |

## 环境要求与构建

- **运行环境**：Windows 10 / 11 (x64)，支持 Direct3D 11 的显卡。
- **构建环境**：[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)（Windows）。

### 发布单文件可执行程序

```powershell
dotnet publish app -c Release -r win-x64 --self-contained true -o dist -p:NuGetAudit=false
```

构建完成后，可执行文件位于 `dist\MechPet_B.exe`。

### 自检与音频探测

```powershell
# 运行离线渲染、物理、表情、音乐节拍锁相与多尺寸防裁切自检
.\dist\MechPet_B.exe --smoke-test

# 实时采样当前系统音频输出 5 秒，输出 BPM / 音量 / 节拍相位到控制台与 audio-probe.log
.\dist\MechPet_B.exe --audio-probe
```

## 项目结构

```text
mech-pet/
├── app/
│   ├── MechPet.csproj   # .NET 8 项目配置（NAudio.Wasapi 2.2.1、FftSharp 2.2.0）
│   ├── Program.cs       # 入口、--smoke-test 与 --audio-probe 自检
│   ├── PetWindow.cs     # 分层透明窗口、DPI 处理、交互输入与右键菜单
│   ├── Renderer.cs      # Direct3D 11 渲染管线与离屏渲染
│   ├── Scene.cs         # GLB 模型加载与场景变换
│   ├── Pet.hlsl         # 模型、表情显示屏、护目镜高光、HUD 与翼膜着色器
│   ├── Motion.cs        # 姿态状态机、待机轨迹、翼膜与音乐舞步混合
│   ├── Flight.cs        # 拖拽、抛飞惯性、视觉边缘碰撞与边缘躲猫猫物理
│   ├── Ribbon.cs        # 可选彩带的弹性动力学模拟
│   ├── Wing.cs          # 翼膜几何与形变数据
│   └── AudioMeter.cs    # WASAPI 环回采集、FFT 低频底鼓检测与 PLL 节拍时钟
├── assets/
│   ├── mech_pet.blend           # Blender 源工程文件
│   └── mech_pet_ribbon_base.glb # 内嵌到程序的运行时 3D 模型
├── blender/
│   └── build_mech_pet.py        # Blender 模型程序化生成脚本
└── renders/                     # 渲染验证图与设计参考图
```

## 依赖项

- [NAudio.Wasapi](https://github.com/naudio/NAudio) `2.2.1` (MIT)
- [FftSharp](https://github.com/swharden/FftSharp) `2.2.0` (MIT)
