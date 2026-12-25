<p align="center"><img src="docs/icon.png" width="128" alt=""></p>
<h1 align="center">ZoomClear</h1>
<p align="center">Zoom into a photo and let local AI clean the spot. Windows 10/11, Greek and English.</p>

Drag a frame around any part of a photo. ZoomClear enlarges it 2×, 4× or 8× and removes noise, blur and JPEG marks. Everything runs on your own PC; photos are never uploaded.

![The head of a bird before and after, with the whole photo in the corner](docs/screenshots/1-kingfisher.jpg)

*A 130 × 100 pixel spot of a small photo: as it is, and 8× larger with the quality Flawless.*

![The eyes of a cat before and after](docs/screenshots/3-cat.jpg)

| Before and after with a line | Feathers | |
| --- | --- | --- |
| ![Line between before and after](docs/screenshots/2-before-after-line.png) | ![Kingfisher before and after](docs/screenshots/4-feathers.png) | ![Another kingfisher before and after](docs/screenshots/5-wings.jpg) |

| Choose the spot | From the phone |
| --- | --- |
| ![A frame around the head of a bird](docs/screenshots/6-choose-the-spot.png) | ![QR code for the phone](docs/phone.png) |

The detail is drawn by the AI, so it looks right but is not proof of what was really there.

<sub>Photos (CC0): [white-throated kingfisher](https://commons.wikimedia.org/wiki/File:White-throated_kingfisher,_Sultanpur.jpg), [kingfisher](https://commons.wikimedia.org/wiki/File:Eisvogel_kingfisher.jpg), [kingfisher about to fly](https://commons.wikimedia.org/wiki/File:Kingfisher_bird_about_to_fly_(Unsplash).jpg), cat from scikit-image.</sub>

## Download

Get **`ZoomClear-Setup-x.y.z.exe`** from the [latest release](https://github.com/polemarxos/ZoomClear/releases/latest), or `ZoomClear-win-x64.zip` to run it from any folder without installing. The app updates itself.

## How it works

1. Open, drop or paste a photo. JPG, PNG, WebP, HEIC, AVIF, JXL, TIFF, PSD, GIF, SVG, camera RAW and many more.
2. Drag a frame around the spot. Zoom with the wheel, move the photo with the right mouse button.
3. Choose how much larger, the quality, and gentle or strong cleaning.
4. Compare before and after, then save, copy, or put the clean spot back into the whole photo.

| Quality | What it does | Model |
| --- | --- | --- |
| Fast | Removes noise, blur and JPEG marks | [4xNomos8kSC](https://huggingface.co/Phips/4xNomos8kSC) |
| Clean | For hard, very blurry spots | [SeedVR2](https://huggingface.co/Comfy-Org/SeedVR2) |
| Maximum detail | The AI adds texture and detail | [Noct Q V4](https://huggingface.co/Noctaluna/Noct-Q-Uncensored-Qwen-Image-2.1) with [Lightning](https://huggingface.co/lightx2v/Qwen-Image-2.1-Lightning) |
| Flawless | Everything together: redrawn from closer up, then cleaned again at the final size. The cleanest picture, and the slowest | Noct Q V4, then SeedVR2 |

Faces are found and repaired with CodeFormer, if you leave that on.

**Good to know:** where a photo has no detail, AI can only guess. Faces, letters and numbers can come out sharp and still be wrong, so don't use the result as proof of what was there. ZoomClear compares every redrawn picture with the photo and takes back what does not belong, and it does not offer Maximum detail and Flawless for very small spots.

## Models for your graphics card

ZoomClear looks at the memory of the graphics card and downloads what suits it.

| Memory | Clean | Maximum detail | Download in all |
| --- | --- | --- | --- |
| 12 GB and more | SeedVR2 7B Sharp | Noct Q V4 | about 22 GB |
| 8 GB | SeedVR2 3B | Noct Q V4 | about 18 GB |
| 6 GB | SeedVR2 3B | Qwen-Image 2.1 Q4 | about 15 GB |
| 4 GB | SeedVR2 3B | – | about 5 GB |
| No card | – | – | under 1 GB, slow |

NVIDIA cards use CUDA, others Vulkan. If you have [LocalMind](https://github.com/polemarxos/LocalMind), its models and its CUDA engine (CUDA 13 on RTX 50 cards) are used from there and not downloaded again. Everything is stored in the `tools` folder next to the app. The bar at the bottom shows how much graphics memory and RAM is free.

## On the phone

Press **Phone**, scan the QR code, and use ZoomClear in the phone's browser: choose or take a photo, drag a frame with a finger, save the result. The PC does the work. It only works in your own network and only with the key in the QR code; photos stay in the memory of the PC and are gone when the server stops.

## Licences

ZoomClear is MIT. It downloads the following from their own pages and does not contain them:

- [stable-diffusion.cpp](https://github.com/leejet/stable-diffusion.cpp) (MIT), ONNX Runtime (MIT), SeedVR2 (Apache 2.0), Qwen3-VL (Apache 2.0)
- 4xNomos8kSC by Philip Hofmann (CC BY 4.0)
- **For non-commercial use only:** Noct Q V4 and Qwen-Image 2.1 (Qwen Research License), CodeFormer (S-Lab License)

Pictures are read and written with [Magick.NET](https://github.com/dlemstra/Magick.NET) (Apache 2.0); QR codes by [QRCoder](https://github.com/Shane32/QRCoder) (MIT).
