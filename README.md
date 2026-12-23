# XNA Model Viewer

[![CI](https://github.com/devpro/xna-model-viewer/actions/workflows/ci.yaml/badge.svg?branch=main)](https://github.com/devpro/xna-model-viewer/actions/workflows/ci.yaml)

![An animated character in the viewer](screenshot.png)

Opens a 3D model and shows it, with its textures, skeleton and animations.
It started in 2008 with the XNA Framework, and now runs on [MonoGame](https://monogame.net/).

## Run

The [.NET 10 SDK](https://dotnet.microsoft.com/download) is the only requirement to run the viewer.

```bash
# shows the models of the repository
dotnet run --project src/ModelViewer

# opens a file, or a folder
dotnet run --project src/ModelViewer -- <path>
```

A file can also be dropped on the window.
The left and right arrows go through the other models of its folder.

## Controls

The window shows the keys that act on the current model.

Input               | Action
--------------------|----------------------------------------
Left, Right         | Previous or next model of the folder
Left button, drag   | Turn
Right button, drag  | Move
Wheel               | Zoom
R                   | Reset the view
U                   | Change the up axis, for a model that lies down
W, T, G, B          | Wireframe, textures, ground, bones
Space, Tab          | Pause, next animation
H                   | Show or hide the help
Escape              | Quit

## Formats

[Assimp](https://github.com/assimp/assimp) reads the files: FBX, glTF, OBJ, Collada, 3DS, STL, PLY, DirectX `.x`, Quake and more.
A Blender file is better exported to glTF first, because Assimp does not follow the recent versions of its format.
Images are read in PNG, JPEG, TGA, BMP, PSD and GIF.

These parts of a model are not shown yet: DDS images, normal maps and other PBR maps, cut-out transparency and morph targets.
An FBX file older than 2011 must be converted first, see [CONTRIBUTING.md](CONTRIBUTING.md).
