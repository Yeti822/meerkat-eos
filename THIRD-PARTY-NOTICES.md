# Third-party notices

## UnityCapture

The bundled virtual-camera filter is **UnityCapture** by Bernhard Schelling (based on UnityCam by MHD Yamen Saraiji). The filter source is MIT licensed. The app includes the prebuilt 64-bit filter binary `VirtualCamera\UnityCaptureFilter64.dll` and registers it as a user-mode DirectShow capture filter.

- Project: <https://github.com/schellingb/UnityCapture>
- Licence: MIT (also included as `VirtualCamera\LICENSE-UnityCapture.txt`)

The MIT licence text, as included with the filter, is below:

```text
Unity Capture
Copyright (c) 2018 Bernhard Schelling

Based on UnityCam
https://github.com/mrayy/UnityCam
Copyright (c) 2016 MHD Yamen Saraiji

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Canon EOS Digital SDK (EDSDK)

Meerkat EOS includes **Canon EOS Digital SDK (EDSDK) 13.11.0** runtime DLLs for Windows x64 (`EDSDK.dll` and `EdsImage.dll`) in its `EDSDK` folder. They are redistributed with the app under the project owner's Canon EOS Digital SDK developer agreement. Use of the EDSDK remains subject to Canon's terms. The redistribution notice is included as `EDSDK\EDSDK-NOTICE.txt`. This project is not affiliated with, sponsored by, or endorsed by Canon Inc.

- Canon developer programme (EMEA): <https://developers.canon-europe.com/developers>
- Canon support SDK page (Americas): <https://www.usa.canon.com/support/sdk>

## .NET and WPF

The app is built with Microsoft .NET and Windows Presentation Foundation. Self-contained publishing includes Microsoft's .NET runtime; its licence is included with the published application's files as appropriate.

## Other components

- Colour/JPEG image handling uses `System.Drawing.Common`, distributed by Microsoft.
- The test-pattern text uses the system-installed Segoe UI font.
- The app icon and test-pattern artwork were created for this project.
