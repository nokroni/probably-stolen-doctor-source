# Doctor · Shop Clinic 1.1.18 source

The original code is licensed under the [Mozilla Public License 2.0](LICENSE).
This export corresponds to source revision 9b5bb66f2e7b66225947e0c28c296194f967f0df.
The Workshop DLL SHA-256 is b457a2c79f7d141c16e1f355fd5739c4174026ea8cb81ea790bb55ec7df0054d.
The host Assembly-CSharp.dll SHA-256 is a9c1024e12fd1d37b8bff7308564a613d15b5074943beb1fb9355aa67ed9b2d6.

Build with PowerShell 7 carrying Roslyn 5.0.0.0 and a retail copy of Probably Stolen.
From this folder, run the following command with a fresh output directory.

    pwsh -NoProfile -File tools/build.ps1 -RuntimeOnly -OutputDirectory ../rebuilt-doctor

Set -GameDirectory when the retail game is installed outside the default Steam path.
To regenerate the original bedside sound effects in assets/audio, run python tools/make-bedside-audio.py from this folder.
See [audio credits](assets/AUDIO-CREDITS.md) for the monitor sample.
