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

## Run

The [.NET 10 SDK](https://dotnet.microsoft.com/download) is the only requirement to run the viewer.
On Linux, it also needs glibc 2.43 or later, which Ubuntu has since 26.04.

```bash
# downloads a library of about 5200 free models, once (5 GB, needs Node.js and git)
node scripts/download_library.mjs

# opens the library
dotnet run --project src/ModelViewer

# opens a file, or a folder
dotnet run --project src/ModelViewer -- <path>
```

The script puts the models in `library`, which git ignores.

## Download for Windows

This command makes a zip that runs without .NET, with the license of each library:

```bash
dotnet publish src/ModelViewer --runtime win-x64 --self-contained -p:ZipTo=$PWD/dist/xna-model-viewer-win-x64.zip
```

## Publish a version

A version tag, such as `v1.0.0`, starts the [PKG workflow](.github/workflows/pkg.yaml).
It makes the downloads for Windows and Linux, and publishes them with their checksums as a GitHub release.

```bash
git switch main
git pull --ff-only
git tag -a v1.0.0 -m "v1.0.0"
git push origin v1.0.0
```

The number of the tag, without the `v`, becomes the version of the viewer.
A tag that already has a release is not published again: a fix gets a new version.

## Options of the viewer

These options come after `--`, with the path of a model.

Option                | Effect
----------------------|--------------------------------------------------------------
`--screenshot <file>` | Ignores the keyboard and the mouse, saves a PNG file, then exits
`--frames 60`         | Sets the number of updates before the screenshot
`--press B,W`         | Presses keys one after the other, before the screenshot
`--click 90x60,r9x9`  | Clicks after the keys, at places in pixels, with `r` for the right button

## Options of the showroom

These options come after `--`, for `src/Showroom`.

Option                      | Effect
----------------------------|------------------------------------------------------------------
`--hall 3`                  | Opens a hall, from 1 to 7
`--screenshot <file>`       | Saves a PNG file, then exits
`--shot 2`                  | Chooses the view of the screenshot, or every view with 0
`--pose x,y,z,tx,ty,tz`     | Looks from a place to another one, instead of a view
`--frames 60`               | Sets the number of updates before the screenshot
`--size 1920x1200`          | Sets the size of the picture
`--quality Ultra`           | Sets the picture: Light, Beautiful or Ultra
`--press Down,Escape`       | Presses keys one after the other, before the screenshot
`--hide`                    | Hides the text

## Material shader

`src/ModelViewer/Drawing/Shaders/Material.fx` gives the color of each pixel, and its comments explain each step.
The key M of the viewer shows what each map holds.

The compiled file is in git, so that a build needs no shader compiler.
After a change, this command compiles it again, on Windows:

```bash
dotnet tool restore
dotnet mgfxc src/ModelViewer/Drawing/Shaders/Material.fx src/ModelViewer/Drawing/Shaders/Material.mgfxo /Profile:OpenGL
```

The two shaders in `src/Showroom/Drawing/Shaders` follow the same rule.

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
