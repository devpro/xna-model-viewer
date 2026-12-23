# Developer's guide

## Setup

### IDE

- Rider (recommended) with [MonoGame plugin](https://plugins.jetbrains.com/plugin/18415-monogame)
- Visual Studio 2026
- Visual Studio Code

### .NET

Add MonoGame templates:

```bash
dotnet new install "MonoGame.Templates.CSharp"
```

<!--
Available templates:

Template Name                               | Short Name        | Tags
--------------------------------------------|-------------------|--------------------------------------------------------------
MonoGame 2D StartKit                        | mg2dstartkit      | MonoGame/Games/Mobile/Android/iOS/Desktop/Windows/Linux/macOS
MonoGame Android Application                | mgandroid         | MonoGame/Games/Mobile/Android
MonoGame Blank 2D StartKit                  | mgblank2dstartkit | MonoGame/Games/Mobile/Android/iOS/Desktop/Windows/Linux/macOS
MonoGame Content Builder                    | mgcb              | MonoGame/Games/Library
MonoGame Content Pipeline Extension         | mgpipeline        | MonoGame/Games/Extensions
MonoGame Cross-Platform Desktop Application | mgdesktopgl       | MonoGame/Games/Desktop/Windows/Linux/macOS
MonoGame Game Library                       | mglib             | MonoGame/Games/Library
MonoGame iOS Application                    | mgios             | MonoGame/Games/Mobile/iOS
MonoGame Shared Library Project             | mgshared          | MonoGame/Games/Library
MonoGame Windows Desktop Application        | mgwindowsdx       | MonoGame/Games/Desktop/Windows
-->

## Build and test

```bash
dotnet build
dotnet test
```

## Options of the viewer

These options come after `--`, with the path of a model.

Option                | Effect
----------------------|--------------------------------------------------------------
`--screenshot <file>` | Ignores the keyboard and the mouse, saves a PNG file, then exits
`--frames 60`         | Sets the number of updates before the screenshot
`--press B,W`         | Presses keys one after the other, before the screenshot

## Roadmap

1. Read DDS images, which most games of the XNA years use.
2. Draw cut-out transparency, for hair, leaves and fences.
3. Load in the background, so that a large file does not freeze the window.
4. List the parts and the materials, and hide a part with a click.
5. Add a time bar and a speed for the animations.
6. Draw normal maps and PBR materials, with a custom shader.
7. Play morph targets, for faces.
8. Load animations from other files, as many packs keep them apart from the character.

## Inspirations

- [MonoGame/MonoGame.Samples](https://github.com/MonoGame/MonoGame.Samples)
- [SimonDarksideJ/XNAGameStudio](https://github.com/SimonDarksideJ/XNAGameStudio) by [DarkGenesis](https://darkgenesis.zenithmoon.com/)
  - Forks: [rbwhitaker/MonoGameSamples](https://github.com/rbwhitaker/MonoGameSamples)

Convert old models with [FBX 2013.3 Converter for Windows 64-bit](https://aps.autodesk.com/developer/overview/fbx-converter-archives), save in ASCII,
edit the file manually to fix the relative path (replace ".." by ".")

<!--
C:\Program Files\Autodesk\FBX\FBX Converter\2013.3\samples
-->

## Run the pipeline locally

[IstarCI](https://github.com/devpro/istarci) runs the GitHub Actions pipeline in Docker before the push.
`istarci add` and `istarci install-hook` set it up for this repository.
