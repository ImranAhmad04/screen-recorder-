# Simple Recorder

A clean, minimalist, 100% offline native Windows 10 screen recorder built with **C#**, **WPF (.NET 8)**, **Windows Graphics Capture**, **WASAPI (NAudio)**, and **Media Foundation (H.264 + AAC MP4)**.

- No subscriptions, no watermarks, no ads, no accounts, no internet required.
- Self-contained `win-x64` executable — no `.NET Runtime` installation needed on your Windows 10 PC.

---

## System Requirements

- **OS**: Windows 10 Version **1903 (Build 18362)** 64-bit or newer (recommended: **Windows 10 Version 2004 / Build 19041+** or Windows 11 64-bit for cursor capture toggle support).
- **Architecture**: 64-bit (`x64`).
- **Disk Space**: At least 500 MB free space in your selected output folder.

---

## Cloud Build via GitHub Actions (No Local Dev Tools Needed)

1. Create a public GitHub repository named `simple-recorder` (do not initialize it with a README).
2. Upload the complete `SimpleRecorder` project files maintaining the folder structure (`SimpleRecorder.sln`, `src/...`, `installer/...`, `.github/workflows/build-windows.yml`, `README.md`).
3. Open the **Actions** tab in your GitHub repository.
4. Click **Build Windows** → **Run workflow** (or push to `main` to trigger automatically).
5. Wait ~3–5 minutes for the `windows-latest` job to complete.
6. Scroll down to **Artifacts** on the completed workflow run and download:
   - **`SimpleRecorder-Installer`** → contains `SimpleRecorder_Setup.exe`
   - **`SimpleRecorder-Windows-x64`** → contains `SimpleRecorder_Portable.zip`

---

## Installation & Uninstallation

### Option A: Standard Installer (`SimpleRecorder_Setup.exe`)
1. Extract the downloaded `SimpleRecorder-Installer` ZIP and double-click `SimpleRecorder_Setup.exe`.
2. Follow the setup wizard (optionally check **Create a desktop shortcut**).
3. Launch **Simple Recorder** from the Start Menu or Desktop.
4. **To Uninstall**: Open **Windows Settings → Apps → Installed apps** (or **Apps & features**), search for **Simple Recorder**, and click **Uninstall**.

### Option B: Portable Version (`SimpleRecorder_Portable.zip`)
1. Extract `SimpleRecorder_Portable.zip` into any folder.
2. Double-click `SimpleRecorder.exe`.
3. **To Remove**: Simply delete the extracted folder.

---

## How to Use

1. Choose **System Audio** (ON by default) and/or **Microphone** (OFF by default).
2. Optionally click **Browse…** to change the save folder (default: `Videos\Simple Recorder`).
3. Click **● RECORD** to capture your primary monitor at ~30 FPS.
4. Click **❚❚ PAUSE** to freeze the timer and pause video/audio capture; click **▶ RESUME** to continue seamlessly in the same MP4 file.
5. Click **■ STOP & SAVE** to finalize `Recording_YYYY-MM-DD_HH-MM-SS.mp4`, then click **Open Folder** to view the saved file.

---

## Windows 10 Verification & QA Test Checklist

After downloading and installing `SimpleRecorder_Setup.exe` on Windows 10:

1. **TEST 1**: Click **RECORD** — verify status turns red (`Recording`) and timer starts counting.
2. **TEST 2**: Record for **30 seconds** with desktop motion and audio playing.
3. **TEST 3**: Click **PAUSE** — verify status turns amber (`Paused`) and timer freezes at `00:00:30`.
4. **TEST 4**: Wait **10 seconds** in real time while paused.
5. **TEST 5**: Click **RESUME** — verify timer resumes smoothly from `00:00:30` without jumping to `00:00:40`.
6. **TEST 6**: Record another **30 seconds**.
7. **TEST 7**: Click **STOP & SAVE** — verify state shows `Stopping` → `Saving…` → `Saved` and **Open Folder** appears.
8. **TEST 8**: Click **Open Folder** and verify `Recording_YYYY-MM-DD_HH-MM-SS.mp4` exists and is non-empty.
9. **TEST 9**: Open the MP4 in Windows Media Player / Movies & TV / VLC and verify crisp video playback.
10. **TEST 10**: Verify total video duration is ~**1:00** (paused 10 seconds excluded, no frozen gap).
11. **TEST 11**: Verify audio matches on-screen events throughout the whole 1-minute clip.
12. **TEST 12**: Start a second recording immediately, and also test a video-only session with both **System Audio** and **Microphone** toggled OFF.
