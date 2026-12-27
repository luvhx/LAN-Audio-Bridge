# Third-party notices

LAN Audio Bridge source code is provided as-is. The repository and its binary
release ZIPs also contain or depend on the following third-party components:

- **Scream** — upstream receiver base by Tom Kistner and contributors,
  Microsoft Public License (MS-PL). The large `receiver/alsa.c` is a modified
  copy of `Receivers/unix/alsa.c` from the upstream project; local changes
  include S32_LE initial format, opt-in conversion for forced parameters and
  diagnostic logging. The original license text is copied to
  `third_party/Scream-LICENSE.txt`.
  Source: https://github.com/duncanthrax/scream
- **NAudio 1.10** — audio endpoint enumeration and WASAPI capture library,
  Microsoft Public License (MS-PL). Binary copies of the unmodified net35
  assembly are included in the portable package. Source: https://github.com/naudio/NAudio
- **musl libc loader** — MIT license. The arm64 musl loader is bundled in the
  phone module so the receiver can run without Alpine or Droidspaces.
  Source: https://musl.libc.org/
- **alsa-lib** — LGPL-2.1-or-later. `libasound.so.2` and the minimal ALSA
  configuration files are bundled in the phone module. The library is loaded
  dynamically by the receiver; up-to-date library sources are available from
  https://www.alsa-project.org/ and the Alpine Linux package archive.
- **VB-Audio Virtual Cable** — Copyright Vincent Burel / VB-Audio. The original,
  unmodified `VBCABLE_Driver_Pack46.zip` (the vendor package adds Arm64 driver
  support) is redistributed as-is with the portable packages and the optional
  MSI driver launcher. VB-CABLE is donationware; its `readme.txt`
  permits copying/diffusing the package as-is, but not integrating it into
  another software installation procedure without author agreement. The main
  application MSI does not contain or install the driver; the separate driver
  launcher MSI uses native Windows Installer UI and lifecycle, but only launches
  the original vendor setup for the actual driver installation. The vendor setup
  requests administrator permission and presents its own terms. Source: https://vb-audio.com/Cable/
- **xDuoo / Link3** are product names of their respective owner. This is an
  independent hobby project, not affiliated with or endorsed by xDuoo.

No warranty is provided. Network audio involves clock drift and lossy fallback
paths when DACs lack native S32_LE/48 kHz support; consult the README for limits.
