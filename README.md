# Doctor · Shop Clinic 1.1.19 source

The original code is licensed under the [Mozilla Public License 2.0](LICENSE).
This export corresponds to source revision 8e73a91acca6a9c9a4b0834c922300e8072bb611.
The Workshop DLL SHA-256 is fb16ae79cf9ef8039b25a9f5119d4ad969ecad41af66a465cb84728d5a9be989.
The host Assembly-CSharp.dll SHA-256 is a9c1024e12fd1d37b8bff7308564a613d15b5074943beb1fb9355aa67ed9b2d6.

The Workshop runtime supplies the revised patient body artwork separately. The bundled source and GitHub export contain the substitute body assets.

Build with PowerShell 7 carrying Roslyn 5.0.0.0 and a retail copy of Probably Stolen.
From this folder, run the following command with a fresh output directory.

    pwsh -NoProfile -File tools/build.ps1 -RuntimeOnly -OutputDirectory ../rebuilt-doctor

Set -GameDirectory when the retail game is installed outside the default Steam path.
To regenerate the original bedside sound effects in assets/audio, run python tools/make-bedside-audio.py from this folder.
See [audio credits](assets/AUDIO-CREDITS.md) for the monitor sample.
