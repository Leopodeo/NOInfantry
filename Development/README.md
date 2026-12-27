# NOInfantry 0.9.24 source code

This snapshot contains the C# source and PowerShell build script for the 0.9.24 release. Get the [Complete package](https://github.com/Leopodeo/NOInfantry/releases/download/noinfantry-v0.9.24/NOInfantry-0.9.24-Complete.zip) to play.

The build script uses PowerShell 7, a local Nuclear Option 0.35.4 installation, BepInEx 5 and the separate authoring resource `SF08.bin`. The public code-only snapshot omits that binary resource, game assemblies, test profiles, development notes and authoring projects. It cannot build independently without those local dependencies.

The bundled [AMMDD 0.6.12 source and tests](https://github.com/Leopodeo/AMMDD/tree/ammdd-v0.6.12) are maintained separately. Only its plugin DLL and documentation ship in the runtime package. [NO Editor Tools](https://github.com/Leopodeo/NOEditorTools) remains optional.
