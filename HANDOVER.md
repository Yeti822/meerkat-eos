# HANDOVER — Meerkat EOS (originally: OBS empty DirectShow device list)

**Written by:** the previous DeepSeek Harness agent (development PC, Windows user `Yeti8`)  
**Date:** 2026-12-23; status updated 2026-12-26  
**For:** the DeepSeek Harness instance now running on the wife's Windows PC (Windows user `laubi`)  
**Project:** [Meerkat EOS](https://github.com/Yeti822/meerkat-eos) — current release **v1.7.0**, app/release commit `6f1e658`

The previous agent never had remote access to the wife's PC; it worked from the development PC and the files/screenshots the user sent. This handover transfers the context to a DeepSeek Harness instance that now has direct local access to her machine.

> **Update — 2026-12-26 (Meerkat EOS 1.7.0):** The OBS empty-device-list investigation below is resolved and the user is streaming; the steps that resolved it were not recorded in this session. Version 1.7.0 adds a selectable output resolution list mirroring all 22 fixed UnityCapture modes (including **960×540**) and **Fit / Stretch / Crop** fitting. The default remains **960×720 + Fit**, and the filter's Device Default remains 960×720. In OBS use **Resolution/FPS Type: Device Default** for 960×720, or **Custom** with the selected resolution for any other size; use **FPS 30** and **Fit to Screen**. Changing the app output does not change OBS, so match the source; the Output tab has **Copy OBS resolution**. CPU performance and green-card troubleshooting are in the README section "OBS flashes the green..." (https://github.com/Yeti822/meerkat-eos#obs-flashes-the-green-unity-has-stopped-sending-image-data-card). The rest of this handover is retained as historical context for the DirectShow enumeration investigation.

> **Historical prompt for the incoming harness:**  
> Read this entire file, then continue the investigation directly on this PC. The immediate mission is to find out why **OBS Studio 33.0.3's "Video Capture Device" Device list is completely empty** even though Meerkat EOS is installed, running, showing a live Canon EOS 70D feed, and reporting its virtual camera as installed. The user reports the issue remains after the latest v1.5.0 Diagnose & repair path; first verify whether v1.5.0 is actually installed and obtain the 1.5.0 diagnostics report. Start read-only: run the 1.5.0 diagnostics with OBS open, read the report and OBS log, then follow the decision tree below. Do not stop an active stream or edit OBS scenes without asking. Do not ask for passwords or remote credentials.

---

## 1. Historical mission — OBS empty device list (resolved)

**Historical reported symptom:**

- OBS Studio **33.0.3** is running.
- OBS **Sources** contains a `Video Capture Device` source and an older custom source named `Canon 70D`.
- In **Properties for 'Video Capture Device'**, the **Device** box is visible and **completely empty**.
- Clicking the Device dropdown shows **no entries at all** — not Meerkat EOS Virtual Camera, and not even the old Canon EOS Utility device.
- Earlier, with OBS **32.0.2**, the same dropdown listed only **Canon EOS Utility**. OBS was later updated to 33.0.3; now no video-input DirectShow device is listed.
- The Meerkat EOS app itself shows the live 70D feed and its VIRTUAL CAMERA row says **Waiting for OBS to open "Meerkat EOS Virtual Camera"**.
- The user reports "That didn't seem to fix the issue" after the v1.5.0 diagnostic/repair work. First verify whether **Meerkat EOS 1.5.0** is installed. No 1.5.0 diagnostic report or support bundle has been sent yet.

**Success condition:** OBS's Video Capture Device Device list shows **Meerkat EOS Virtual Camera**, the user selects it, and OBS displays the live feed. (They should remove or ignore the old `Canon 70D` source.)

---

## 2. Read this first: run the app's diagnostics

The v1.5.0 app has a built-in diagnostic tool. It is the single fastest source of truth. It was designed specifically for this issue.

First confirm the installed version:

```powershell
$exe = "$env:LOCALAPPDATA\Programs\MeerkatEOS\MeerkatEOS.exe"
Get-Item $exe | Select-Object FullName, LastWriteTime
(Get-Item $exe).VersionInfo | Format-List ProductVersion, FileVersion
```

The footer should also show **Diagnose** (only 1.5.0+ has it). If the app is still 1.4.0, install v1.5.0:
[MeerkatEOS-Setup.exe](https://github.com/Yeti822/meerkat-eos/releases/latest/download/MeerkatEOS-Setup.exe).

Then:

1. Fully start **OBS** as the normal `laubi` user and open the empty **Video Capture Device → Properties** once (so the OBS log records the enumeration attempt).
2. Keep Meerkat EOS running and connected to the 70D if possible.
3. Ask the user before restarting OBS if they are actively streaming. Do not edit or delete OBS scenes.
4. Run one or both commands below.

```powershell
$exe = "$env:LOCALAPPDATA\Programs\MeerkatEOS\MeerkatEOS.exe"

# Fast text report (runs even while the main app is open; exits)
$report = "$env:USERPROFILE\Desktop\meerkat-diagnostics.txt"
Start-Process -FilePath $exe -ArgumentList "--diagnostics-report", $report -Wait
Get-Content $report

# Full support bundle: report + app log + settings + recent OBS logs
$bundle = "$env:USERPROFILE\Desktop\meerkat-support.zip"
Start-Process -FilePath $exe -ArgumentList "--diagnostics-bundle", $bundle -Wait
```

Or open the GUI: app footer **Diagnose** → **Run diagnostics** → **Save support bundle…**. The toolbar also has `MeerkatEOS.exe --diagnostics`.

The report contains:

- `KEY FINDINGS` with `[PASS]`, `[WARN]`, `[FAIL]`, `[INFO]`.
- App version/path/user/elevation and OneDrive detection.
- Per-user Meerkat virtual-camera registration + expected filter DLL.
- Windows DirectShow **video-input device enumeration** (the list OBS reads).
- Raw DirectShow category registrations and any **broken entries** (missing filter DLLs).
- OBS running state, executable, version, 64-bit state, Windows account owner, same-user check, elevation.
- Latest OBS logs (and OBS log paths), with DShow/video-device/error lines.
- Desktop-camera privacy registry values.
- Repair notes.

**Critical:** if OBS is not running when diagnostics run, the report cannot check OBS's account, architecture, or device list. Run it with OBS open.

---

## 3. What is already confirmed on her PC

These facts come from the app log and screenshots supplied before this handover.

- Windows account: `laubi`.
- The Canon EOS 70D is detected over USB through the bundled EDSDK and Meerkat EOS shows live video.
- The app was originally extracted to:
  `C:\Users\laubi\OneDrive\Documents\MeerkatEOS-win-x64`.
- At 09:58 on 2026-12-23, the v1.4.0 installer installed the app to:
  `C:\Users\laubi\AppData\Local\Programs\MeerkatEOS`.
- The installer registered the virtual camera:
  `C:\Users\laubi\AppData\Local\Programs\MeerkatEOS\VirtualCamera\UnityCaptureFilter64.dll`.
- The app log later shows the **installed copy** starting:
  `C:\Users\laubi\AppData\Local\Programs\MeerkatEOS\EDSDK` and
  `virtual camera installed=True; device=Meerkat EOS Virtual Camera`.
- The app's VIRTUAL CAMERA row reported:
  **Installed as “Meerkat EOS Virtual Camera”** and later **Waiting for OBS to open...**.
- OBS is **33.0.3** (title bar). It was previously **32.0.2**, where the Device list showed only **Canon EOS Utility**.
- After updating OBS to 33.0.3, the Device list is **empty**. The old `Canon 70D` source is still in the OBS scene list.
- Applog excerpt (her PC):
  - `09:58:56 [VirtualCamera] Registered virtual camera from installer. ... Local\Programs\MeerkatEOS\...`
  - `10:10:40 [App] Started. ... Local\Programs\MeerkatEOS\EDSDK; virtual camera installed=True`.
  - `10:10:53 [Video] Live frames: 960x640 -> 1920x1080; upscaled=True; letterboxed=True`.
- The old OneDrive app copy may still exist. Launching it could overwrite the HKCU registration back to the OneDrive path.

**Likely irrelevant / do not waste time on:**

- Windows Device Manager will **not** show a DirectShow/COM filter like Meerkat. It is not a PnP device. The old Canon entry is a device/driver, which is why it appears there.
- The app's live feed proves EDSDK and the camera work. It does not prove OBS sees the DirectShow filter.
- The app is already installed in a local folder; the OneDrive path alone is no longer the active registration path.

**Still unknown:**

- Whether v1.5.0 is actually installed and whether Diagnose/Repair produced a report.
- Whether Windows DirectShow enumeration on her PC lists Meerkat (the diagnostic report answers this).
- What the OBS log says about win-dshow/video-device enumeration.
- Whether OBS and Meerkat run under the same Windows account/SID, and OBS's exact 64-bit state.
- Whether OBS was installed from the official installer, Microsoft Store, Steam, or a repack; whether its profile/plugins are intact.
- Whether the old Canon filter/driver is still installed/registered or was only partially removed.
- Whether Windows camera privacy or security software blocks the filter/OBS.

---

## 4. What has been tried and what it showed

### Version 1.3.0 — automatic virtual-camera registration

- On startup, 1.3.0 re-registers the per-user DirectShow filter if missing/stale.
- On the development PC this was verified by deleting the registration, restarting, and seeing Windows/FFmpeg re-enumerate it.
- Her app still did not show Meerkat in OBS, with OBS 32.0.2.

### Version 1.4.0 — per-user installer

- Added an Inno Setup installer that installs under
  `%LOCALAPPDATA%\Programs\MeerkatEOS`, creates Start Menu/uninstall entries, and registers the camera during setup.
- Verified on the development PC: installer registers the installed path; uninstall removes files, shortcut, ARP entry, and camera registration.
- Her app log confirms the installer ran and registered the installed path.
- OBS still showed no Meerkat.

### Version 1.5.0 — Diagnose & repair tool (superseded by 1.6.0)

- Added the diagnostics window, Windows DirectShow COM enumeration, broken-registration detection/cleanup, OBS process/account/version/log probing, camera privacy checks, support bundle export, and CLI switches.
- Verified on the development PC:
  - Installer/updater work.
  - Diagnostics lists Meerkat through Windows DirectShow.
  - A fake broken category entry was detected and removed while Meerkat survived.
  - OBS 33.0.3 was detected as 64-bit, same Windows user, version 33.0.3.
  - Support bundle creation works.
  - Repair UI works when no system-wide broken entries are present.
  - 35 automated tests pass.
- Her user reports **Repair did not fix the issue**. The 1.5.0 report/bundle from her PC is the missing evidence.

### Version 1.6.0 — native camera output and CPU reduction (superseded by 1.6.1)

- Removed all app-side upscaling, cropping and letterboxing. Meerkat EOS now sends the camera's native live-view frame to UnityCapture: 960×640 on the EOS 70D; 1024×680 for the built-in test pattern.
- Removed the GDI+ upscaler, the full-frame BGRA preview copy, and the Output size/Fitting controls. The in-app monitoring preview updates at 20 fps; the virtual-camera feed still receives the camera's frames.
- The Output tab now shows the native size and has a **Copy OBS resolution** button.
- OBS uses **Resolution/FPS Type: Custom**, the exact native size (for example `960x640`), **FPS 30**, and **Fit to Screen**. Leaving OBS on Device Default at 1920×1080 now produces UnityCapture's blue/pink resolution-mismatch card.
- Verified on the development PC: 1024×680 test pattern captured through FFmpeg at 1024×680 and through OBS Studio 33.0.3 with a Custom 1024×680 source and 30 fps; the app log reports `native, no scaling`. Installer 1.6.0 silently upgraded the installed dev copy; 33 automated tests pass.
- The green UnityCapture "sending stopped" fallback still exists; it appears after about one second without a new frame. For CPU/hardware-encoder/game-load guidance, see the README section listed at the top. The current report from the user is green flashing under game CPU load; the 1.6.0 native-output changes are the app-side response.

### Version 1.6.1 — 960×720 default for OBS (superseded by 1.7.0)

- The user reported OBS did not like 960×640. Meerkat EOS now composes every frame into a fixed **960×720** output. The 70D's 960×640 picture is centred 1:1 with 40 px black bars top/bottom; the 1024×680 test pattern is downscaled. Nothing is stretched or upscaled.
- The bundled UnityCapture 64-bit and 32-bit DLLs were modified so their first/default mode is 960×720 (1920×1080 remains later in the mode list). `vendor/UnityCapture/UnityCaptureFilter.cpp` was reordered to match.
- Verified on the development PC: FFmpeg captured 960×720; OBS Studio 33.0.3 on **Device Default** logged `resolution: 960x720` and rendered the test pattern; installer 1.6.1 silently upgraded the installed dev copy and its installed filter default is 960×720; 36 automated tests pass.
- OBS source settings: use **Device Default** (or Custom `960x720`), FPS 30, Fit to Screen. Existing sources set to Custom `960x640`/`1024x680` must be changed. Close OBS before installing/updating because the filter DLL changes.
- 70D performance: the 960×640→960×720 path is a 1:1 row copy (no GDI+ scaling); only the 1024×680 test pattern uses the downscale path. The app preview updates at 20 fps.

### Version 1.7.0 — selectable output resolutions and Fit/Stretch/Crop (current release)

- The Output tab now offers all 22 fixed UnityCapture modes plus the custom filter slot: 960×720 (default), 960×540, 1280×720, 1920×1080, 2560×1440, 3840×2160, 640×360, 480×270, 256×144, 1440×1080, 1920×1440, 2880×2160, 640×480, 480×360, 320×240, 192×144, 1280×800, 1680×1050, 1920×1200, 2560×1600, 2880×1800 and 1440×900.
- Fitting modes: **Fit** (bars), **Stretch** (fill, changes aspect) and **Crop** (fill, cuts edges).
- Default remains 960×720 + Fit; filter Device Default remains 960×720. The selected output and mode persist as `ObsOutputWidth`, `ObsOutputHeight`, `ObsOutputScaling`; old 1.5.0 output fields are deliberately ignored.
- OBS must match the selected output: Device Default only for 960×720; otherwise Custom with the selected resolution. The Output tab shows the selected resolution and Copy OBS resolution. Changing the app output does not change OBS.
- Verified on the development PC: UI selection of 960×540 Crop and 1280×720 Stretch updated the engine/log/settings; FFmpeg captured 960×540, 1280×720 and 3840×2160; OBS 33.0.3 with Custom 960×540 rendered; filter Device Default remains 960×720; installer 1.7.0 silently upgraded the installed dev copy; 38 automated tests pass.
- CPU: the default 960×640→960×720 Fit path remains a fast 1:1 copy; 960×540 Crop is also a fast 1:1 crop. Other modes/sizes use GDI+ scaling and are more CPU-heavy; let OBS scale if possible.

### Other things already ruled out or changed

- OBS was updated from 32.0.2 to 33.0.3. This did not restore the Meerkat device and the Device list became completely empty (the old Canon entry also disappeared).
- The device name was not selected at the time of the last screenshots; the `Device` combo is genuinely blank at the top of the dialog (not merely scrolled off).
- The Meerkat app's live video works; this is not an EDSDK/camera issue.
- Windows DirectShow COM enumeration on the **development PC** sees Meerkat. The issue has not been reproduced there. The development OBS 33.0.3 works with the same app/filter.

---

## 5. Decision tree — what to do after reading the report

### Case A: Report says `[PASS] Windows DirectShow enumeration lists Meerkat EOS Virtual Camera`

Windows sees the filter. The remaining failure is on the OBS side. Check, in this order:

1. **OBS account:** report says `OBS same Windows user as Meerkat EOS`. If `no`, run OBS under `laubi` (same account). A per-user HKCU filter is invisible to another Windows account. Elevation under the same account is fine; elevation under a different admin account is not.
2. **OBS bitness:** report says `OBS 64-bit`. If `no`, install official 64-bit OBS.
3. **OBS version/install source:** OBS 33.0.3 should be official 64-bit. Ask where it was installed from. A Store/MSIX/repack or broken update is a suspect.
4. **OBS log:** look for `Failed to enumerate`, `Failed to load`, `Blocked loading`, `win-dshow`, or DShow errors. The report includes the relevant lines.
5. **OBS plugin/config:** fully close OBS and try a **fresh, separate official OBS 33.0.3 64-bit installation/portable copy with a new profile and scene collection**. Do not import the current scenes. Add a Video Capture Device. If Meerkat appears in the fresh OBS, the original OBS profile/plugin/config is the issue. Back up the existing OBS profile before changing it.
6. **OBS scene remnant:** the old `Canon 70D` source is stale. Removing that source is safe and clean, but it is not expected to make a blank Device list populate by itself.
7. **Antivirus/security:** check whether the filter DLL (`UnityCaptureFilter64.dll`) is quarantined/blocked or whether OBS's process is prevented from loading it. OBS's DLL blocklist in 32.0.2/33.0.3 targets `unitycapturefilter64bit.dll`, not our `UnityCaptureFilter64.dll`; verify with the OBS log.
8. **Camera privacy:** Settings → Privacy & security → Camera → ensure **Let desktop apps access your camera** is on. The report includes the raw registry values.
9. **OBS reinstall:** if a fresh portable OBS still cannot enumerate, reinstall official OBS Studio 33.0.3 64-bit. If even a fresh OBS lists zero devices, this is an OBS/DirectShow platform issue, not a Meerkat code issue.
10. **Do not register the Meerkat filter machine-wide with a user-profile DLL path.** The current installer is per-user. A per-machine solution would need a per-machine install to a shared path plus HKLM COM registration; it is not currently implemented.

### Case B: Report says `[FAIL] Windows DirectShow enumeration does not list Meerkat EOS Virtual Camera`

Windows itself cannot see the filter. Focus the app/registration/COM path:

1. Check the report's `Registered DLL`, `Friendly name`, registered CLSID/category instance, and `Registration points at this install`.
2. Click **Diagnose → Repair** again (it re-registers and removes only broken entries).
3. Check `C:\Users\laubi\AppData\Local\Programs\MeerkatEOS\VirtualCamera\UnityCaptureFilter64.dll` exists and is readable.
4. Check HKCU class/category keys (see commands below).
5. Check for broken video-device entries; Repair removes only those whose filter DLL is missing. If Repair lists system-wide (`HKLM`) broken entries, allow the UAC prompt.
6. Check the app is actually running from `Local\Programs\MeerkatEOS`, not the OneDrive copy.
7. Reboot Windows after cleanup.
8. Check security software/antivirus quarantine of the filter DLL.
9. If OBS runs under a different account, use the same account or build a per-machine solution.

### Case C: Windows DirectShow enumerates **zero** devices

- The Device list being empty is expected if Windows itself has no registered video-input devices; the report shows the raw category entries.
- Check broken entries and the Canon leftovers.
- If the only registered device should be Meerkat, then the failure is in Meerkat's filter registration/loading, not OBS's dropdown.
- Reboot and re-run diagnostics.

### Case D: The old Canon device

It is a leftover. Cleanup steps, if not already completed:

- Remove the `Canon 70D` source from OBS (do not delete the rest of the scenes).
- Settings → Apps → Installed apps: uninstall **EOS Webcam Utility** if still present.
- Device Manager → View → Show hidden devices → check **Cameras**, **Imaging devices**, and **Sound, video and game controllers** for Canon entries and remove leftover Canon devices. Reboot.
- Do not delete normal cameras or random DirectShow registrations.

---

## 6. Exact inspection commands

These are read-only. Run in PowerShell on her PC.

```powershell
# App version / installed files
$exe = "$env:LOCALAPPDATA\Programs\MeerkatEOS\MeerkatEOS.exe"
(Get-Item $exe).VersionInfo | Format-List ProductVersion, FileVersion
Get-ChildItem "$env:LOCALAPPDATA\Programs\MeerkatEOS" | Select-Object Name

# OBS process(es) and image path
Get-Process obs64, obs32 -ErrorAction SilentlyContinue |
    Select-Object Id, ProcessName, Path, MainWindowTitle

# OBS logs
$obsLogs = "$env:APPDATA\obs-studio\logs"
if (Test-Path $obsLogs) {
    Get-ChildItem $obsLogs\*.txt |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 3 FullName, LastWriteTime, Length
}

# Meerkat app log tail
Get-Content "$env:LOCALAPPDATA\MeerkatEOS\logs\app.log" -Tail 60

# Raw per-user DirectShow video-device registrations
Get-ChildItem "HKCU:\Software\Classes\CLSID\{860BB310-5D01-11D0-BD3B-00A0C911CE86}\Instance" -ErrorAction SilentlyContinue |
    ForEach-Object {
        $p = Get-ItemProperty $_.PSPath
        [pscustomobject]@{
            Instance    = $_.PSChildName
            FriendlyName= $p.FriendlyName
            CLSID       = $p.CLSID
        }
    }

# Raw machine-wide DirectShow video-device registrations
Get-ChildItem "HKLM:\SOFTWARE\Classes\CLSID\{860BB310-5D01-11D0-BD3B-00A0C911CE86}\Instance" -ErrorAction SilentlyContinue |
    ForEach-Object {
        $p = Get-ItemProperty $_.PSPath
        [pscustomobject]@{
            Instance    = $_.PSChildName
            FriendlyName= $p.FriendlyName
            CLSID       = $p.CLSID
        }
    }

# Meerkat filter registration
Get-ItemProperty "HKCU:\Software\Classes\CLSID\{5C2CD55C-92AD-4999-8666-912BD3E70010}\InprocServer32"
Get-ItemProperty "HKCU:\Software\Classes\CLSID\{860BB310-5D01-11D0-BD3B-00A0C911CE86}\Instance\{5C2CD55C-92AD-4999-8666-912BD3E70010}"

# Camera privacy values
Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam" -ErrorAction SilentlyContinue
Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam\NonPackaged" -ErrorAction SilentlyContinue
```

Useful key IDs:

- Meerkat/UnityCapture 64-bit filter CLSID: `{5C2CD55C-92AD-4999-8666-912BD3E70010}`
- DirectShow video-input category CLSID: `{860BB310-5D01-11D0-BD3B-00A0C911CE86}`
- Device friendly name: `Meerkat EOS Virtual Camera`
- DLL: `VirtualCamera\UnityCaptureFilter64.dll`

**The diagnostics report does most of this automatically. Prefer running it first; custom commands are for confirming what it reports.**

---

## 7. Project facts

- **Repo:** <https://github.com/Yeti822/meerkat-eos> (public).
- **Original development checkout:** `C:\Users\Yeti8\Documents\deepseek-harness\Naughty workspace\canon70d-webcam` (development PC, user `Yeti8`).
- **App/release commit:** `6f1e658` (Add selectable output resolutions and Fit/Stretch/Crop); the release tag `v1.7.0` points at this commit.
- **Current version:** **1.7.0**.
- **Latest release:** <https://github.com/Yeti822/meerkat-eos/releases/tag/v1.7.0>.
- **Installer (per-user, no admin):** [MeerkatEOS-Setup.exe](https://github.com/Yeti822/meerkat-eos/releases/latest/download/MeerkatEOS-Setup.exe).
  - SHA-256: `668CD7BF8985990CC60D129C2C7C8906C4909FBFEC5ED54C35F442D0B0AE7F95`
- **Portable ZIP (also the in-app updater asset):** `MeerkatEOS-win-x64.zip`.
  - SHA-256: `5C39319B1D9811B6CF5AEC991F7DCE42DBE2CEDD0D2EAF23979BD3A04FB95E89`
- Installer SHA file: `MeerkatEOS-Setup.exe.sha256`.
- The app's in-app **Check for updates** reads GitHub Releases, downloads `MeerkatEOS-win-x64.zip` + its `.sha256`, verifies SHA-256, closes, swaps files, and restarts.
- The installer is **per-user** and requires no admin; installs to
  `%LOCALAPPDATA%\Programs\MeerkatEOS`.
- App data:
  - Settings: `%LOCALAPPDATA%\MeerkatEOS\settings.json`
  - App log: `%LOCALAPPDATA%\MeerkatEOS\logs\app.log`
  - Diagnostics output: `%LOCALAPPDATA%\MeerkatEOS\diagnostics\`
- SDK: bundled Canon EDSDK 13.11.0 x64 under `EDSDK\`.
- Virtual camera: 64-bit UnityCapture DirectShow filter, MIT-licensed, registered per Windows user in HKCU.
- No kernel driver, service, or scheduled task.
- The camera is a physical **Canon EOS 70D**, firmware 1.1.3, EF-S 18-135mm f/3.5-5.6 IS STM. Its native USB live view is 960×640 and runs at ~30 fps. Since 1.7.0 the output size and Fit/Stretch/Crop mode are selectable; the default remains 960×720 Fit (40 px bars top/bottom), and OBS handles canvas scaling.

---

## 8. Architecture and code map

```
src\Canon70DWebcam.Core\
  Camera\CanonCameraSession.cs         EDSDK camera connection/live view
  Interop\EdsdkWorker.cs               serialized EDSDK work
  Models\...                           camera values/models
  VirtualCamera\VirtualCameraInstallation.cs
                                       HKCU/COM registration of the UnityCapture filter
  VirtualCamera\DirectShowVideoDeviceInventory.cs
                                       Windows DirectShow COM enumeration; raw category
                                       registrations; missing-DLL orphan detection/removal
  Updates\ReleaseVersion.cs            version parsing/normalization
src\Canon70DWebcam.App\
  MainWindow.xaml(.cs)                 main UI, footer Diagnose/updates, closing cleanup
  DiagnosticsWindow.xaml(.cs)          Diagnose & repair UI
  ViewModels\MainViewModel.cs          connection, controls, VC state, settings
  Services\DiagnosticsService.cs       report generation + OBS log/bundle collection
  Services\WindowsProcessProbe.cs      OBS process owner/elevation/architecture/version
  Services\AppSetupMode.cs             CLI register/unregister/clean/diagnostics modes
  Services\AppUpdateService.cs         GitHub check/download/verify
  Services\AppUpdateInstaller.cs       update helper/apply
  Services\AppPaths.cs                 AppData paths
  Services\AppLog.cs                   app log
  Services\VirtualCamera... (Core)     registration
installer\MeerkatEOS.iss               Inno Setup installer, per-user
README.md                               full user documentation
```

### Build and test

Requirements: Windows 11, **.NET 11 SDK**, **Inno Setup 6** for the installer.

```powershell
git clone https://github.com/Yeti822/meerkat-eos.git
cd meerkat-eos

dotnet build MeerkatEOS.slnx
dotnet test tests\Canon70DWebcam.Tests\Canon70DWebcam.Tests.csproj -c Release

dotnet publish src\Canon70DWebcam.App\Canon70DWebcam.App.csproj `
  -c Release -r win-x64 --self-contained true -o dist\MeerkatEOS-win-x64

& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer\MeerkatEOS.iss
```

35 automated tests pass. The app is self-contained; no separate .NET install is needed. Do not ship `.pdb` files in the installer or portable ZIP (the installer excludes them and the current ZIP has none).

### Relevant hidden CLI switches

```text
--demo                         select test pattern
--connect                      connect at startup
--snapshot <path>              render UI to PNG and exit
--tab <0-3>                    select tab
--stats                        log frame stats
--diagnostics                  open the Diagnose & repair window
--diagnostics-report <path>    write a text report and exit
--diagnostics-bundle <path>    write a support ZIP and exit
--clean-orphaned-video-devices elevated helper used by Repair for HKLM entries
--register-virtual-camera      internal; used by installer
--unregister-virtual-camera    internal; used by uninstaller
```

The diagnostics CLI modes bypass the single-instance mutex, so a report can be taken while the app is open.

---

## 9. The diagnostics tool — behavior and limitations

- Windows DirectShow **COM enumeration** is done with `ICreateDevEnum` for the video-input category. It should replicate the set of DirectShow devices OBS sees.
- If the COM moniker lacks a friendly name, it maps the moniker's filter CLSID to the raw category's `FriendlyName`; otherwise it shows the COM display name. This was needed on the development PC.
- The report marks **broken registrations** only when the category instance's filter class has no existing `InprocServer32` file. It does **not** remove a present Canon filter.
- **Repair**:
  - Re-registers Meerkat in HKCU.
  - Removes orphaned/broken HKCU video-input category entries directly.
  - If broken HKLM entries exist, prompts for UAC and runs an elevated helper (`--clean-orphaned-video-devices`) to remove those.
  - Does not remove the Meerkat registration, normal cameras, OBS sources/scenes, or app settings.
  - Does not restart or modify OBS.
- The elevated-HKLM cleanup path was reviewed but was not exercised on the original development PC because that environment had no HKLM orphans and no elevated test. Verify on her machine if it triggers.
- OBS logs: the report reads the latest two files under `%APPDATA%\obs-studio\logs` and includes relevant DShow/video-device/error lines. The support bundle includes the full recent OBS logs plus app log/settings.
- If OBS is not running, OBS account/architecture/version-while-running fields will be unknown. Start OBS and open the properties dialog first.
- Report/bundle contain local paths and Windows usernames. Treat them as support data, not public files.

---

## 10. What the previous agent had not yet done

- Not seen the **1.5.0 diagnostic report/support bundle from her PC**.
- Not seen an OBS log from her PC in enough detail to diagnose the empty Device list.
- Not confirmed whether OBS and Meerkat run under the same Windows account/SID.
- Not confirmed whether Windows DirectShow enumeration on her PC lists Meerkat.
- Not tested a **fresh portable OBS 33.0.3** on her PC.
- Not confirmed OBS install source (official installer/Store/Steam/repack).
- Not confirmed whether the leftover Canon driver/filter is still present or only partially removed.
- Not reproduced the issue on the development PC.
- Not implemented or tested a per-machine/all-users virtual-camera installation option.
- The user reports the issue remains after the latest diagnostics/repair attempt; we do not know whether v1.5.0 was installed or what its report showed.

---

## 11. Constraints, safety, and what not to do

- **Do not** stop a live OBS stream without asking the user. Back up OBS scenes/profile before any OBS change.
- **Do not** ask for passwords, remote-access credentials, or GitHub tokens. The repo is public.
- **Do not** delete normal cameras or bulk-delete DirectShow registry entries. Use the app's orphan-only cleanup.
- **Do not** remove the `Canon 70D` source from OBS if the user wants it preserved; first confirm. Removing it is cleanup, not the likely fix.
- **Do not** install the app from the OneDrive portable copy; use the installed `%LOCALAPPDATA%\Programs\MeerkatEOS` copy.
- **Do not** run a per-user Meerkat filter under a different Windows account and expect it to appear in OBS.
- **Do not** upload the user's personal camera screenshots/logs to a public repo without consent. This handover intentionally contains no personal images.
- The app and installer are unsigned; SmartScreen may warn. The app is per-user; no admin is required for install/registration.
- The camera's USB live view is ~30 fps; 60 fps/4K are app output options, not camera-native. That is unrelated to the empty OBS device list.
- If the next agent changes code, the release mechanism on the development PC:
  - Bump `<Version>` in `Canon70DWebcam.App.csproj`, `app.manifest`, and `installer\MeerkatEOS.iss`.
  - Build, test, publish, compile installer, create ZIP, update SHA files, update release notes, create GitHub release with installer + ZIP + checksums.
  - The app's in-app updater reads the ZIP; the installer is separate. Do not change the ZIP asset name.
  - The incoming harness may not have GitHub push auth; produce a patch/report for the repo owner instead of force-pushing.

---

## 12. Suggested order for the incoming harness

1. Confirm 1.5.0 is installed (footer **Diagnose** present).
2. Start OBS as `laubi`; open the Video Capture Device Properties.
3. Run `MeerkatEOS.exe --diagnostics-bundle <path>` (while app+OBS are running).
4. Read `report.txt` from the bundle and inspect its **KEY FINDINGS**:
   - Does Windows DirectShow list Meerkat?
   - Are there broken entries?
   - Does OBS run under the same account and 64-bit?
   - What do the OBS log excerpts say?
5. Follow the decision tree above.
6. If Windows sees Meerkat but OBS is empty, test a clean portable OBS 33.0.3/new profile before changing the existing scene.
7. If Windows does not see Meerkat, repair/re-register and inspect the filter path/security/registration.
8. Send the support bundle (or its report + OBS.log) to the previous agent/user if code changes are needed.
9. Do not give up after repeating the same Repair; the key missing data is the 1.5.0 report from her machine.

**Current status from the previous agent:** all app/installer/updater/diagnostics work is complete and released as v1.7.0 (selectable 22-mode output; Fit/Stretch/Crop; default 960×720 + Fit; filter Device Default 960×720). The earlier OBS/Windows DirectShow empty-device-list problem is historical; the user is streaming. The current performance symptom is green UnityCapture frames under game CPU load, addressed by the output/CPU changes and the hardware-encoder/game-load guidance in the README.
