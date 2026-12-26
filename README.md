# Meerkat EOS

**Download the Windows installer (~49 MB):** [MeerkatEOS-Setup.exe](https://github.com/Yeti822/meerkat-eos/releases/latest/download/MeerkatEOS-Setup.exe) · [SHA-256 checksum](https://github.com/Yeti822/meerkat-eos/releases/latest/download/MeerkatEOS-Setup.exe.sha256)

Portable ZIP (also the asset used by the in-app updater): [MeerkatEOS-win-x64.zip](https://github.com/Yeti822/meerkat-eos/releases/latest/download/MeerkatEOS-win-x64.zip) · [SHA-256 checksum](https://github.com/Yeti822/meerkat-eos/releases/latest/download/MeerkatEOS-win-x64.zip.sha256)

The Canon EDSDK is bundled; no separate Canon SDK setup is required. See [Bundled Canon EDSDK](#bundled-canon-edsdk).

The installer is **per-user and needs no administrator rights**. It installs to `%LOCALAPPDATA%\Programs\MeerkatEOS`, creates a Start Menu shortcut and an uninstall entry, and registers the virtual camera automatically. Using the installer keeps the app and its DirectShow filter out of OneDrive/synced Documents folders.

> The green **Code → Download ZIP** button on GitHub downloads source only and contains no executable. Use the installer or release ZIP above for the built app. If you use the portable ZIP, extract the whole folder outside OneDrive and run `MeerkatEOS.exe`.

A Windows desktop app that replaces Canon EOS Utility for **Canon EOS 70D USB live-view streaming**. It talks to the camera through Canon's EDSDK, exposes the camera controls the SDK provides, and registers a real DirectShow virtual webcam that OBS can select like any other capture device.

No kernel-mode driver, no Canon subscription, no EOS Webcam Utility.

![Meerkat EOS running the simulated 70D feed](docs/screenshot.png)

---

## Read this first: resolution and frame-rate limits

This app does not use EOS Webcam Utility. It talks directly to the camera with Canon's EDSDK and composes the live-view picture into the output size you select for the virtual camera. The default is **960×720**, which is also the bundled UnityCapture filter's **Device Default**, so a fresh OBS source can use Device Default without a Custom resolution.

The output list mirrors every fixed mode the bundled filter advertises, including **960×540**, 640×360, 1280×720, 1920×1080, 2560×1440, 3840×2160, 4:3 sizes such as 1440×1080 and 1920×1440, and 16:10 sizes. Full list:

`960×720` (default), `960×540`, `1280×720`, `1920×1080`, `2560×1440`, `3840×2160`, `640×360`, `480×270`, `256×144`, `1440×1080`, `1920×1440`, `2880×2160`, `640×480`, `480×360`, `320×240`, `192×144`, `1280×800`, `1680×1050`, `1920×1200`, `2560×1600`, `2880×1800`, `1440×900`.

Choose how the picture is placed:

- **Fit** preserves the aspect ratio and adds bars if needed.
- **Stretch** fills the output and changes the aspect ratio.
- **Crop** fills the output, preserves the aspect ratio and cuts the edges.

The EOS 70D's USB live view is limited to **about 30 fps**. The camera's 720p60 mode is a movie-recording mode, not a 60 fps EDSDK live-view feed. This app does not fake 60 fps by repeating frames. A 60 fps OBS canvas can be configured, but the camera motion would still be 30 fps.

On the EOS 70D used to validate this build, the USB feed is **960×640** (3:2). With the default **960×720 + Fit**, Meerkat centres that picture at 1:1 and adds 40 pixels of black above and below. The built-in 1024×680 test pattern is downscaled for that default. The overlay reports both sizes:

- `USB 960×640` is the source frame.
- `OUT 960×720 · Fit` is the virtual-camera output.

OBS can scale the selected output to your canvas on its GPU. That changes the stream/canvas size; it cannot add detail the camera did not send. If you need true native 1080p from a 70D, the reliable route is the camera's HDMI output into an HDMI capture device.

> **OBS compatibility note:** the app's selected output resolution and OBS's requested resolution must match. Use **Resolution/FPS Type: Device Default** for `960x720`, or **Custom** (or the matching mode) for any other selected size such as `960x540`. Use **FPS 30** and **Fit to Screen**. Changing the output in Meerkat EOS does **not** change OBS; use the **Copy OBS resolution** button on the Output tab. Existing OBS sources still on the old Custom `960x640`/`1024x680` must be changed. Fully close and reopen OBS after updating the app so it loads the new filter default.

Audio is not carried by this USB live-view path. Continue using an HDMI capture, USB interface, or another OBS audio source.

---

## Features

- Connects to one Canon EOS 70D over USB through Canon's EDSDK.
- Bundles Canon EDSDK 13.11.0 x64 and loads it automatically at startup; no separate SDK download/copy is required.
- Live view preview inside the app, plus a DirectShow virtual camera for OBS.
- 60 Hz live-view polling on a high-resolution timer, so the app keeps up with the 70D's real 30 fps feed instead of being limited by its own 30 Hz pacing.
- Camera controls exposed in the app:
  - Aperture, shutter speed, ISO.
  - Exposure compensation and metering mode.
  - White balance presets and color temperature.
  - Picture Style.
  - Current AF operation (read-only) and live-view AF area mode.
  - AF On pulse (autofocus start and release).
  - Manual focus drive (Near 1/2/3 and Far 1/2/3).
- Shows the camera's current shooting mode and which settings the current mode allows.
- Selectable output resolution: all 22 UnityCapture fixed modes, including **960×540**, 1280×720, 1920×1080, 2560×1440, 3840×2160, 4:3 and 16:10 sizes.
- Selectable fitting: **Fit** (letterbox/pillarbox), **Stretch** (fill; changes aspect) and **Crop** (fill; cuts edges).
- Default **960×720 + Fit**: the 70D's 960×640 picture is centred at 1:1 with 40px bars top/bottom. The filter's **Device Default** is 960×720, so OBS's device-default source mode matches the default.
- Built-in test pattern so you can verify the virtual camera and OBS without the camera.
- Per-user Windows installer (no administrator prompt) that installs to a local Programs folder, creates Start Menu and uninstall entries, and registers the virtual camera.
- Automatic per-user virtual-camera registration at startup — no administrator prompt and no click needed; stale registrations from a moved app copy are repaired.
- In-app removal of the virtual-camera registration (which suppresses auto-registration until you reinstall it manually).
- Built-in **Diagnose & repair** window that checks the installed copy, Windows DirectShow video-device enumeration, broken filter registrations, OBS process/account/architecture, camera privacy, and OBS logs; it can re-register the camera and remove broken DirectShow entries, and save a support bundle.
- **Check for updates** button that checks GitHub Releases and self-updates with SHA-256 verification.
- Logs and settings under `%LOCALAPPDATA%\MeerkatEOS`.

---

## Requirements

- Windows 11 (64-bit).
- OBS Studio (64-bit). Validated with OBS Studio 33.0.3. The virtual camera is a 64-bit DirectShow filter.
- Canon EOS 70D, powered on, with a data-capable USB cable.
- Canon EDSDK 13.11.0 x64 — bundled with the app, no separate installation required.
- The app package is self-contained; it does not require a separate .NET installation.
- The installer is per-user and installs to `%LOCALAPPDATA%\Programs\MeerkatEOS`; it does not require administrator rights.

### Bundled Canon EDSDK

Meerkat EOS bundles **Canon EOS Digital SDK (EDSDK) 13.11.0** runtime DLLs for Windows x64 (`EDSDK.dll` and `EdsImage.dll`) in its `EDSDK` folder. The app loads them automatically at startup; there is no separate download, copy or folder-selection step.

EDSDK is Canon's proprietary software. It is redistributed with this app under the project owner's Canon EOS Digital SDK developer agreement, and use remains subject to Canon's EDSDK terms. If you package or redistribute the app yourself, make sure your distribution complies with Canon's agreement. This project is not affiliated with, sponsored by, or endorsed by Canon Inc.

For reference: <https://www.usa.canon.com/support/sdk>

The notice is also in `EDSDK\EDSDK-NOTICE.txt`. If the app reports an EDSDK error, the files may be missing or quarantined by security software: reinstall the app, or use **Locate folder…** to select another folder containing the Windows 64-bit EDSDK DLLs. Do not copy Canon's files into `C:\Windows`.

---

## Quick start

### 1. Install and launch

Run **MeerkatEOS-Setup.exe**. It installs the app, EDSDK, and virtual-camera filter under `%LOCALAPPDATA%\Programs\MeerkatEOS`, creates a Start Menu shortcut, registers the virtual camera, and adds an **Apps & Features** uninstall entry. No administrator rights are needed.

If you prefer the portable ZIP, extract the whole folder outside OneDrive (do not run from inside the ZIP) and launch `MeerkatEOS.exe`.

> Use one copy. If you previously used a portable copy, stop using and remove it after installing; launching that older copy would re-register the virtual camera to its old path.

### 2. Virtual camera (automatic)

The installer registers the user-mode DirectShow filter. On startup, the app also checks the registration and repairs it if it is missing or stale. The device is named **Meerkat EOS Virtual Camera**.

If OBS was already running during installation or first launch, fully close and reopen OBS. The **Install virtual camera** / **Reinstall virtual camera** buttons remain available if the device is ever missing or if you previously used **Remove user registration**.

### 3. Verify without the camera (recommended)

1. Set **Source** to **Test pattern (demo)**.
2. Click **Start test pattern**.
3. In OBS, add **Video Capture Device** and select **Meerkat EOS Virtual Camera**.
4. Set **Resolution/FPS Type** to **Device Default** for the default 960×720, or **Custom** with the selected output resolution, set **FPS** to **30**, and set the source transform to **Fit to Screen**. The app's **Output** tab shows the selected size and has a **Copy OBS resolution** button for the Custom field.

You should see the simulated test card at the selected output, scaled into your OBS canvas. The on-screen test card is clearly labelled `SIMULATED 70D FEED`.

### 4. Connect the 70D

1. Close **EOS Utility**, **EOS Webcam Utility**, and any other tethering software. Only one application can own the camera's USB connection.
2. Set the 70D's mode dial to **Movie** for the normal 16:9 streaming live view. (For manual movie exposure, set the camera's movie exposure option to Manual too.)
3. Connect the 70D with USB and turn it on.
4. In the app, set **Source** to **Canon EOS 70D (USB)** and click **Connect camera**.
5. Check the preview. The overlay shows the 960×640 USB source, the selected output and the chosen fitting mode.

If the app says the camera is busy, close EOS Utility / EOS Webcam Utility and try again.

### 5. OBS

1. In OBS, add a **Video Capture Device** source.
2. Choose **Meerkat EOS Virtual Camera**.
3. Set **Resolution/FPS Type** to **Device Default** for the default 960×720, or **Custom** (or the matching mode) for the output selected in the app.
4. Set **FPS** to **30**.
5. Set the source transform to **Fit to Screen** (or use Fill/crop in OBS if you prefer).

The virtual-camera protocol is fixed-resolution: the app sends the selected output and OBS must request that size. A mismatch shows the filter's blue/pink "resolution mismatch" card. OBS then scales it to the canvas using the GPU. If your source still requests the old `960x640` or `1024x680`, change it to the selected output.

---

## Updates

Use **Check for updates** in the footer. The app reads the latest release of <https://github.com/Yeti822/meerkat-eos>, compares its version, and only offers an update when the release is newer.

If you accept, it downloads `MeerkatEOS-win-x64.zip` and its SHA-256 file, verifies the hash, extracts the release, closes, replaces the app files, and restarts. The app folder must be writable; no administrator rights are used. OBS can normally stay open. If an update includes a changed virtual-camera filter and OBS is using the old one, the app tells you to close OBS and click the button again.

The updater is included from version 1.3.0 onward. The per-user installer is included from version 1.4.0 onward; it places the app in a writable local folder, so the in-app updater continues to work without administrator rights. Future releases do not require rerunning the installer: use **Check for updates**. If a download or check fails, the app shows the error and remains usable; the release can also be downloaded manually from the Releases page.

---

## Diagnose & repair

Click **Diagnose** in the footer to open the diagnostic window. It checks:

- The running app version and whether it is the installed copy.
- The per-user Meerkat virtual-camera registration and filter DLL.
- The Windows DirectShow **Video Input Device** list that OBS itself uses.
- Broken DirectShow video-device entries whose filter DLL is missing.
- OBS's running process, version, 64/32-bit architecture, Windows user and elevation.
- Camera privacy settings for desktop apps.
- The latest OBS logs, including DirectShow/video-device errors.

The **Repair** button re-registers Meerkat's virtual camera and removes only broken DirectShow entries whose filter DLL is missing. It does not remove normal cameras or the Meerkat registration. Broken per-user entries are removed directly; broken system-wide (`HKLM`) entries trigger one UAC prompt. Restart OBS afterward.

**Copy report** copies the text report. **Save support bundle…** writes a ZIP with the report, app log, settings, and recent OBS logs. The report and bundle contain local paths and Windows user names; review before sharing.

The same report can be produced from a command prompt:

```text
MeerkatEOS.exe --diagnostics
MeerkatEOS.exe --diagnostics-report C:\temp\report.txt
MeerkatEOS.exe --diagnostics-bundle C:\temp\support.zip
```

---

## Camera controls

The app reads the camera's current values and the list of values the camera says it accepts. Unavailable controls are disabled. Some values (such as shooting mode and AF operation) are shown for information but are read-only in Canon's EDSDK on the 70D.

The app cannot turn the 70D's physical mode dial. Set it on the camera. Aperture, shutter and ISO are accepted only when the current camera mode and lens allow them. Exposure compensation is typically unavailable in full Manual.

The 70D has a physical mode dial and Canon's EDSDK does not let a computer change it. **Manual** is the mode for full manual exposure; **Movie** is the normal mode for 16:9 movie live view.

### AF / MF

- **AF On** starts the camera's live-view autofocus, holds it briefly, then sends the AF-OFF release. The release matters: leaving AF-ON active can make later camera changes fail as “camera busy”.
- **AF operation** is displayed for information only. Canon's EDSDK reference marks `kEdsPropID_AFMode` as read-only; set One-Shot AF, AI Servo AF, AI Focus AF or Manual Focus on the 70D itself.
- **Live-view AF area** is settable where the camera reports options.
- **Manual focus drive** sends the six EDSDK near/far focus commands.
- Some lenses require their physical **AF/MF** switch to be moved. AF On needs the lens in AF; manual focus drive needs MF. The app cannot change that switch.
- **Click-to-focus is not available** in Canon's public EDSDK for the 70D. Use AF On or the near/far focus buttons. (The focus point can still be selected on the camera.)

### Other limitations

- The app is a live-view/webcam tool, not a replacement for every EOS Utility feature. Still capture, movie recording to the card, card downloads and every camera menu setting are not implemented.
- The SDK does not expose literally every setting. Controls are limited to what EDSDK makes available for the 70D. In particular, AF operation is read-only through the SDK.
- Audio is not included.
- The app is designed for the EOS 70D. If another EOS model is connected it warns that behaviour may differ, but may still connect.

---

## Virtual camera details

The virtual camera is the 64-bit DirectShow source filter from **UnityCapture** (MIT licensed), bundled with the app and registered per Windows user under `HKCU\Software\Classes\CLSID`. It is user-mode COM; it is not a kernel driver or service.

- Registered name: **Meerkat EOS Virtual Camera**.
- The filter supports a range of DirectShow modes and custom sizes (width must be a multiple of 4). Its **Device Default** is **960×720**. Meerkat's selectable output list mirrors every fixed filter mode. In OBS use **Device Default** for 960×720, or **Custom** with the selected resolution for anything else.
- Because it is registered in `HKCU`, it is visible to applications running as the same Windows user. Use a 64-bit capture application such as 64-bit OBS.
- The app holds the camera directly, not EOS Utility or EOS Webcam Utility.
- To remove the registration: open the **Output** tab and click **Remove user registration**. That suppresses automatic startup registration until you use **Install virtual camera** / **Reinstall virtual camera** again.
- On every startup the app checks that the registration points at the current app copy and repairs it automatically if it is missing or stale.
- The installer registers the filter from its local `%LOCALAPPDATA%\Programs\MeerkatEOS` folder. Keep using the installed copy; a portable copy under OneDrive/synced Documents can leave the registered DLL unavailable to OBS.

If the capture app does not show the device after installation, fully restart the capture app. If it still does not appear, check that the app reports it as installed in the Virtual Camera status row. If an older UnityCapture installation already exists as “Unity Video Capture”, use **Reinstall virtual camera** on the Output tab to register it under this app's name.

---

## Troubleshooting

### EDSDK not found / could not load

- The notice appears only if the bundled EDSDK could not be loaded.
- The `EDSDK` folder next to `MeerkatEOS.exe` should contain `EDSDK.dll` and `EdsImage.dll`.
- If the DLLs were quarantined or removed, restore them/reinstall the app.
- If you have another Windows 64-bit EDSDK folder, use **Locate folder…** and select the folder containing `EDSDK.dll`.
- Do not mix 32-bit and 64-bit files.
- If Windows SmartScreen/antivirus blocks the app or its DLLs, allow them for your own app folder.

### No camera found or camera busy

- Close EOS Utility, EOS Webcam Utility and any other camera app.
- Turn the 70D off and on again, and try a different USB port/cable.
- Use a data-capable USB cable (not a charge-only cable).
- Other tethering apps can hold the camera. Close them.
- Reconnect the USB cable, then click **Connect camera** again.

### Live view does not start

The app tries for about five seconds, then reports the problem and closes the connection.

- Set the camera's mode dial to Movie.
- Enable live view on the camera if its current mode requires it.
- Make sure EOS Utility is fully closed.
- Check that the lens is attached and the camera is not in sleep mode.
- Reconnect and try again.

### OBS does not list Meerkat EOS Virtual Camera

1. Click **Diagnose** in the app footer and run the diagnostics. Use **Save support bundle…** if you need to send the report. Use **Repair** if broken video-device entries are found, then fully restart OBS.
2. Use the **installer** and run the app from `%LOCALAPPDATA%\Programs\MeerkatEOS`. Do not run a portable copy from OneDrive or a synced Documents folder; OBS must load the filter DLL from the registered path, and OneDrive/sync or controlled-folder protection can make that path unavailable to OBS.
3. In the app, check the **VIRTUAL CAMERA** row. It should say **Installed as “Meerkat EOS Virtual Camera”**. If not, open **Output** and click **Reinstall virtual camera**.
4. Fully close OBS (confirm `obs64.exe` is gone in Task Manager), then reopen it.
5. Add **Video Capture Device** and choose **Meerkat EOS Virtual Camera**; do not use Audio Input Capture.
6. Confirm OBS Studio is 64-bit and current. The filter is 64-bit DirectShow.
7. If another copy of Meerkat EOS was previously used from a different folder, stop using and remove it; starting it can re-register the camera to that old folder.

OBS has a Windows DLL blocklist for the older generic `UnityCaptureFilter64bit.dll`; this app registers the differently named `UnityCaptureFilter64.dll`. A `Blocked loading` line in the OBS log is still worth checking if none of the above helps.

### OBS shows a coloured card instead of the camera

1. Make sure the app says **Connected** and you can see live view or the test pattern.
2. Select **Meerkat EOS Virtual Camera** again in OBS.
3. Match the output selected in Meerkat EOS: **Device Default** for 960×720, or **Custom** with the selected resolution. Set **FPS 30**. An existing Custom `960x640`/`1024x680` source must be changed.
4. Restart OBS if you installed the virtual camera while OBS was open.
5. If the card says "Unity has not started sending image data", the app is not streaming yet or OBS was already open before the app connected. Wait a couple of seconds or reselect the device. (The UnityCapture filter supplies its own fallback card text.)
6. If the card is **green** and says "Unity has stopped sending image data", see [OBS flashes the green "Unity has stopped sending image data" card](#obs-flashes-the-green-unity-has-stopped-sending-image-data-card). It means OBS has not received a new frame for about one second; it is UnityCapture's built-in fallback, not an EDSDK camera error.

### OBS flashes the green "Unity has stopped sending image data" card

The default UnityCapture "sending stopped" card is a solid green key. It appears after roughly **one second without a new frame** from Meerkat EOS. That means the app's frame pipeline or OBS was starved, not that the 70D camera failed.

- Check Task Manager while streaming: compare CPU for the game, `obs64.exe` and `MeerkatEOS.exe`.
- In OBS, set **Settings → Output → Streaming → Encoder** to a hardware encoder (NVIDIA NVENC, AMD AMF or Intel QuickSync) if it is still on x264. This is usually the largest CPU saving.
- Use **FPS 30** in OBS unless the stream needs 60. The camera feed is only 30 fps.
- Meerkat EOS 1.7.0 sends the selected output. Match it in OBS (**Device Default** for 960×720, otherwise **Custom** with the selected resolution), use **FPS 30**, and **Fit to Screen**; let OBS scale it on the GPU. Higher output resolutions and Stretch/Crop can increase CPU use in the app.
- Make sure only one OBS source is using **Meerkat EOS Virtual Camera**.
- If a game is maxing the CPU, cap its frame rate or lower CPU-heavy settings; otherwise it can starve both OBS and Meerkat. Setting OBS/Meerkat to Above Normal priority is only a stopgap.
- Close unused browser docks and extra multi-streaming features.

If the green is visible only in the Twitch/recorded output while OBS's own preview is clean, the encoder/GPU is the likely bottleneck; a hardware encoder is still the first fix. If it is visible in OBS's preview with the green UnityCapture text, the app-to-OBS frame delivery is stalling.

### OBS shows the image stretched or with bars

Meerkat EOS now has its own **Fitting** control on the Output tab:

- **Fit** preserves the aspect ratio and adds bars if needed.
- **Stretch** fills the app's output frame and changes the aspect ratio.
- **Crop** fills the app's output frame, preserves aspect and cuts the edges.

After that, use OBS's source transform to fit the selected output into the canvas:

- **Fit to Screen** shows the whole output and fills unused canvas with black.
- **Stretch to Screen** fills the canvas but changes the aspect ratio.
- **Fill** in OBS's source transform crops the edges as needed.

### How do I stream 1080p, 2K or 4K?

You have two choices:

- Select 1920×1080, 2560×1440 or 3840×2160 in Meerkat EOS (and set OBS to the same resolution). Meerkat performs the scaling; this uses more CPU, especially at 4K.
- Keep the lighter 960×720 or 960×540 output and let OBS scale it to a 1080p/2K/4K canvas on the GPU.

Neither adds camera detail the 70D did not send. The source and output sizes are shown in the `USB …` and `OUT … · Fit/Stretch/Crop` chips.

### Why is the output not 60 fps?

The 70D's USB live view is a 30 fps feed. Increasing the OBS canvas or capture rate to 60 fps only repeats those 30 camera frames, so the app leaves the live-view pipeline at the camera's real rate.

### A setting will not change

- Check the camera's mode dial and its movie exposure setting.
- Some settings (for example exposure compensation in Manual) are not available in the current mode.
- **AF operation is read-only** in Canon's EDSDK; change it with the camera's controls. Live-view AF area is settable.
- **AF On** needs the lens AF/MF switch in AF; **manual focus drive** needs it in MF.
- If the app says the camera is busy, let any autofocus finish, check the lens AF/MF switch and mode dial, and close EOS Utility / EOS Webcam Utility if it is running.
- The app refreshes from the camera every two seconds; the selected value may briefly return to the camera's current value while it confirms.
- If the lens or camera rejects a value, the status bar and log show the EDSDK error.

### App crashes or behaves unexpectedly

Click **Open logs** in the bottom-right corner, or open:

```text
%LOCALAPPDATA%\MeerkatEOS\logs\app.log
```

The log records mode, errors, connection events and the source/output live-view sizes. Please include it if you need help.

---

## Uninstall

For the installed app:

1. Close OBS and Meerkat EOS.
2. Open **Windows Settings → Apps → Installed apps**, select **Meerkat EOS**, and choose **Uninstall**.
3. The uninstaller removes the app files, Start Menu shortcut, uninstall entry, and the per-user virtual-camera registration.
4. Optional: delete `%LOCALAPPDATA%\MeerkatEOS` to remove settings and logs.

For a portable copy, open **Output**, click **Remove user registration**, close the app, and delete the extracted folder.

The bundled EDSDK files are in the app's `EDSDK` folder and go with it. No kernel driver, service or scheduled task is installed.

---

## Files and settings

Installed location:

```text
%LOCALAPPDATA%\Programs\MeerkatEOS\
  MeerkatEOS.exe              app
  EDSDK\                           bundled Canon EDSDK 13.11.0 x64 runtime + notice
  VirtualCamera\UnityCaptureFilter64.dll   bundled DirectShow filter
  VirtualCamera\LICENSE-UnityCapture.txt   MIT licence and attribution
  docs\screenshot.png              this README's image
  README.md
  THIRD-PARTY-NOTICES.md
  unins000.exe                     uninstaller
```

User data (shared by installed and portable copies):

```text
%LOCALAPPDATA%\MeerkatEOS\settings.json
%LOCALAPPDATA%\MeerkatEOS\logs\app.log
```

The app ships as a per-user installer and as a portable ZIP. It is not code-signed. Windows SmartScreen may warn the first time; use "More info → Run anyway" if you trust the file.

---

## Build and test

Requirements: Windows 11, .NET 11 SDK, and Inno Setup 6 for the installer.

```powershell
# Build everything
dotnet build MeerkatEOS.slnx

# Hardware-free automated tests
dotnet test tests\Canon70DWebcam.Tests\Canon70DWebcam.Tests.csproj

# Self-contained publish
dotnet publish src\Canon70DWebcam.App\Canon70DWebcam.App.csproj `
  -c Release -r win-x64 --self-contained true -o dist\MeerkatEOS-win-x64

# Compile the per-user installer (Inno Setup 6)
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer\MeerkatEOS.iss
```

The app build includes the bundled EDSDK; the automated tests don't require a camera or any separate SDK installation. The installer compiles from `dist\MeerkatEOS-win-x64` to `dist\MeerkatEOS-Setup.exe`.

### Developer diagnostics

The app supports these hidden command-line switches (useful for UI checks):

```text
--demo              select the test pattern source
--connect           connect the selected source at startup
--snapshot <path>   after 2.5 seconds, render the app's UI to a PNG and exit
--tab <0-3>         select the Exposure/Color/Focus/Output tab
--stats             log input/output and virtual-camera send stats every 2 seconds
--diagnostics       open the Diagnose & repair window after startup
--diagnostics-report <path>   write a diagnostics text report and exit
--diagnostics-bundle <path>   write a diagnostics support ZIP and exit
```

Example:

```text
MeerkatEOS.exe --demo --connect --snapshot C:\temp\ui.png --tab 3
```

### Source layout

```text
src\Canon70DWebcam.Core\    camera session, EDSDK interop, frame pipeline, virtual-camera sender
src\Canon70DWebcam.App\     WPF UI, settings, logs
tests\Canon70DWebcam.Tests\ hardware-free tests
installer\MeerkatEOS.iss    per-user Inno Setup installer
vendor\UnityCapture\        bundled filter binaries and licence
EDSDK\                      bundled Canon EDSDK 13.11.0 x64 runtime and notice
```

---

## Validation status

Hardware validation was performed on a physical **Canon EOS 70D** (firmware 1.1.3, EF-S 18-135mm f/3.5-5.6 IS STM) over USB, using the Windows 64-bit EDSDK 13.11.0 API.

- The 70D was detected, an EDSDK session opened, and live view started.
- The tested 70D's native USB live-view frame was **960×640**. The earlier 1.3–1.5 releases upscaled that frame to 1080p/2K/4K; 1.6.0 sent it natively; 1.6.1 made 960×720 the fixed output. Since 1.7.0 the output size and Fit/Stretch/Crop mode are selectable, with 960×720 + Fit as the default.
- Aperture, shutter speed, ISO, metering mode, white balance, color temperature and Picture Style values were changed and read back from the camera.
- Manual focus drive Near/Far commands were accepted with the lens AF/MF switch in MF. With the switch in AF, AF On was triggered and released; the camera then accepted exposure changes, confirming it was no longer AF-busy.
- AF operation values are read-only in EDSDK; live-view AF area changes were accepted.
- The app's per-user virtual camera appeared to FFmpeg and to **OBS Studio 33.0.3** as **Meerkat EOS Virtual Camera**.
- 1.6.1 fixed-output validation: the 1024×680 test pattern was captured through FFmpeg at 960×720 and through OBS 33.0.3 with the source on Device Default (the filter's default is 960×720), at 30 fps.
- 1.7.0 selectable-output validation: selecting 960×540 Crop and 1280×720 Stretch through the actual Output-tab controls updated the frame engine, app log and saved settings. FFmpeg captured 960×540, 1280×720 and 3840×2160 outputs. OBS Studio 33.0.3 with a Custom 960×540 source rendered the 960×540 output; Device Default still selects the 960×720 default. The test suite also covers 70D-equivalent 960×640→960×720 Fit, Fit upscaling/downscaling and Crop.
- 38 automated tests pass, covering value mapping, Fit (bars, upscale, downscale), Stretch, Crop, buffer reuse, UnityCapture's vertical-flip requirement, JPEG decoding, the test source, release-version comparison and the virtual-camera shared-memory handshake.
- The test-pattern virtual-camera path was also captured through FFmpeg, and the UI was checked with an off-screen WPF render.
- The version 1.4.0 per-user installer was tested on Windows 11 under a non-administrator account: silent install, Start Menu shortcut, Add/Remove Programs entry, app launch, and the virtual-camera registration moving to `%LOCALAPPDATA%\Programs\MeerkatEOS\VirtualCamera\UnityCaptureFilter64.dll`. Uninstall removed the app files, shortcut, uninstall entry, and virtual-camera registration. The app closed without the earlier shutdown exception.
- The 1.5.0 diagnostics tool was exercised against the installed app: Windows DirectShow enumeration listed Meerkat; a deliberately created broken video-device registration was detected and removed while Meerkat's registration remained; OBS 33.0.3's process, 64-bit architecture, and matching Windows user were detected; the report and support bundle were generated; and the Repair button completed with no remaining broken entries.
- The in-app updater was tested end to end from a temporary 1.2.9 build against the public v1.3.0 release: GitHub check, SHA-256 verification, file swap, and restart as 1.3.0.

Things still caveated or untested:

- **Movie mode** was not tested because the camera was left in M mode. In M the feed is 3:2; switch the mode dial to Movie for native 16:9 framing, or use Meerkat's Fit/Stretch/Crop and OBS's source transform to handle the aspect ratio.
- **60 fps** was not achievable: the 70D's USB EDSDK live view is 30 fps. Polling at 60 Hz confirmed the app can keep up with the camera's 30 fps frames; it does not make the camera produce 60. 60 fps output would only repeat frames.
- **Exposure compensation** was disabled in M, as expected. It was not tested in a mode that allows it.
- AF On was sent and released, but autofocus lock quality was not measured with a focus chart.
- The 1.7.0 default 70D path (960×640→960×720 Fit) remains a fast 1:1 copy with no GDI+ scaling; 960×540 Crop is also a fast 1:1 crop. Other resolutions/modes use GDI+ scaling and will use more CPU, especially 1080p/2K/4K and Stretch. The in-app preview updates at 20 fps and the virtual-camera feed still receives every camera frame. The 70D's 960×640 frame has not been re-benchmarked on this development PC since the 1.6.x changes.
- Other capture applications besides FFmpeg and OBS were not tested.
- The tested 70D's USB feed was 960×640, not native 1080p. True native 1080p from a 70D requires HDMI capture.

The app now bundles the Canon EDSDK 13.11.0 x64 runtime DLLs under the project owner's Canon developer agreement, so no separate library installation is needed. The same DLLs were used for the validation above.

The EDSDK-facing code follows Canon's published EDSDK API and API reference. Other EOS 70D bodies, lenses and modes may still behave differently; use the logs and status messages if anything unexpected happens.

---

## Credits and licensing

- **Canon EOS Digital SDK (EDSDK)** 13.11.0 x64 is bundled with the app and redistributed under the project owner's Canon developer agreement. Use remains subject to Canon's terms. This project is not affiliated with or endorsed by Canon.
- **UnityCapture** DirectShow filter, Copyright (c) 2018 Bernhard Schelling, based on UnityCam by MHD Yamen Saraiji, is included under the MIT licence. Its licence is in `VirtualCamera\LICENSE-UnityCapture.txt`.
- .NET and WPF are Microsoft technologies.
- The app icon and test-pattern artwork are part of this project.

See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for details.
