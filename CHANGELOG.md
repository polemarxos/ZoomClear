# Changelog

## 1.1.2

- Nothing about AI models happens when ZoomClear starts: no question and no search on the disks. It looks for them when a photo is opened, or when you open the models or the settings.
- The real file name of the model that will be used is shown under the choice of model, with the app it comes from. The models window shows it for every file.
- You can download a copy for ZoomClear even when LocalMind or PastTint already has the file, one by one or all together.

## 1.1.1

- A window at the start lists the files that ZoomClear downloaded and no longer needs, with their sizes. You choose which ones to delete; nothing is deleted without asking. Later you find it in Settings > Old files.

## 1.1.0

- One way for every spot: a Qwen-Image model zooms in and draws the detail, then SeedVR2 enlarges it to the final size.
- The model that draws follows the memory of the graphics card: Qwen-Image Edit 2511 (8 steps) from 16 GB, Qwen-Image 2.1 (4 steps) below. You can also choose it yourself. Both are the official models in INT8 and replace Noct Q V4.
- Choose "No LoRA" or a LoRA that LocalMind or PastTint already has. Only those that fit the chosen model are listed; speed LoRAs and LoRAs for adult pictures are not.
- Files that PastTint already has (SeedVR2 and the AI engine) are used from there, as with LocalMind.
- No more qualities to choose from: every spot gets the best one. The scale and gentle or strong stay.
- 4xNomos8kSC, CodeFormer, YuNet and ONNX Runtime are gone. Their files are deleted from the tools folder at the first start.

## 1.0.0

- Open a photo, drag a frame around a spot and get it 2, 4 or 8 times larger and clean.
- Four qualities: Fast (4xNomos8kSC), Clean (SeedVR2), Maximum detail (Noct Q V4 with 4-step Lightning) and Flawless (all of them, cleaned again at the final size).
- The bar at the bottom shows the free graphics memory and RAM.
- ZoomClear chooses and downloads the models that suit the memory of the graphics card. Models that LocalMind already has are used from there, and so is its CUDA 13 engine.
- Faces are found and repaired by themselves (CodeFormer), with a strength you choose.
- Before/after line, save as PNG, JPG, WebP or TIFF, copy, or put the clean spot back into the whole photo.
- Use it from the phone: scan a QR code, choose or take a photo, drag the frame with a finger.
- Opens nearly every picture file: JPG, PNG, WebP, HEIC, AVIF, JXL, TIFF, PSD, GIF, SVG, camera RAW and more.
- When the AI draws something that was not in the photo, ZoomClear notices it and keeps the cleaned photo there.
- Greek and English, dark and light. Everything runs on your PC.
