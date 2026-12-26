<p align="center"><img src="docs/icon.png" width="128" alt=""></p>
<h1 align="center">ZoomClear</h1>
<p align="center">Zoom into a photo and let local AI clean the spot. Windows 10/11, Greek and English.</p>

Drag a frame around any part of a photo. ZoomClear enlarges it 2×, 4× or 8× and turns noise, blur and JPEG marks into clean detail. Everything runs on your own PC; photos are never uploaded.

![The head of a bird before and after, with the whole photo in the corner](docs/screenshots/1-kingfisher.jpg)

*A 130 × 100 pixel spot of a small photo: as it is, and 8× larger.*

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
3. Choose how much larger, and gentle or strong.
4. Compare before and after, then save, copy, or put the clean spot back into the whole photo.

Two AI models work one after the other:

| Step | Model |
| --- | --- |
| 1. Zooms in and draws the detail | [Qwen-Image Edit 2511](https://huggingface.co/cardamonnl/Qwen-Image-Edit-2511-int8-convrot) with 8-step [Lightning](https://huggingface.co/lightx2v/Qwen-Image-Edit-2511-Lightning), or [Qwen-Image 2.1](https://huggingface.co/Comfy-Org/Qwen-Image-2.1) with 4-step [Lightning](https://huggingface.co/lightx2v/Qwen-Image-2.1-Lightning) |
| 2. Enlarges it to the final size | [SeedVR2](https://huggingface.co/Comfy-Org/SeedVR2) |

Gentle keeps a third of the photo as it is in the picture, strong uses all of the new detail.

**Good to know:** where a photo has no detail, AI can only guess. Faces, letters and numbers can come out sharp and still be wrong, so don't use the result as proof of what was there. ZoomClear compares every redrawn picture with the photo and takes back what does not belong, and spots under 48 pixels are only enlarged.

## Models for your graphics card

ZoomClear looks at the memory of the graphics card and downloads what suits it.

| Memory | Draws the detail | SeedVR2 | Download in all |
| --- | --- | --- | --- |
| 16 GB and more | Qwen-Image Edit 2511 | 7B Sharp | about 35 GB |
| 12 GB | Qwen-Image 2.1 | 7B Sharp | about 22 GB |
| 8 GB | Qwen-Image 2.1 | 3B | about 17 GB |
| Less, or no card | Qwen-Image 2.1, very slow | 3B | about 17 GB |

You can also choose the model yourself. Qwen-Image Edit 2511 works best with about 30 GB of RAM or more, because the part that the card can't hold waits there.

NVIDIA cards use CUDA, others Vulkan. If you have [LocalMind](https://github.com/polemarxos/LocalMind), its models and its CUDA engine (CUDA 13 on RTX 50 cards) are used from there and not downloaded again. The same goes for the SeedVR2 files and the engine of [PastTint](https://github.com/polemarxos/PastTint). Everything is stored in the `tools` folder next to the app. The bar at the bottom shows how much graphics memory and RAM is free.

**LoRAs:** the list shows the LoRAs of LocalMind and PastTint that fit the chosen model; "No LoRA" is the standard. Speed LoRAs are not listed, because the right one is always used, and neither are LoRAs for adult pictures.

## On the phone

Press **Phone**, scan the QR code, and use ZoomClear in the phone's browser: choose or take a photo, drag a frame with a finger, save the result. The PC does the work. It only works in your own network and only with the key in the QR code; photos stay in the memory of the PC and are gone when the server stops.

## Licences

ZoomClear is MIT. It downloads the following from their own pages and does not contain them:

- [stable-diffusion.cpp](https://github.com/leejet/stable-diffusion.cpp) (MIT), SeedVR2 (Apache 2.0), Qwen3-VL (Apache 2.0)
- Qwen-Image Edit 2511 and Qwen2.5-VL 7B (Apache 2.0)
- **For non-commercial use only:** Qwen-Image 2.1 (Qwen Research License)

Pictures are read and written with [Magick.NET](https://github.com/dlemstra/Magick.NET) (Apache 2.0); QR codes by [QRCoder](https://github.com/Shane32/QRCoder) (MIT).
