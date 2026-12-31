# XNA Model Viewer

[![CI](https://github.com/devpro/xna-model-viewer/actions/workflows/ci.yaml/badge.svg?branch=main)](https://github.com/devpro/xna-model-viewer/actions/workflows/ci.yaml)

![An animated character in the viewer](screenshot.png)

Opens a 3D model and shows it, with its materials, skeleton and animations.
It started in 2008 with the XNA Framework, and now runs on [MonoGame](https://monogame.net/).

![A car, a skull, a lamp, a lion, flowers in glass and a silk pouf in the viewer](gallery.png)

## Run

Each [release](https://github.com/devpro/xna-model-viewer/releases/latest) has a download for Windows and one for Linux, which run without .NET.
The commands below open the viewer only when the download has the checksum of the release.

### Windows

In Git Bash, which comes with [Git for Windows](https://gitforwindows.org):

```bash
file=xna-model-viewer-win-x64.zip
url=https://github.com/devpro/xna-model-viewer/releases/latest/download
curl -fLO "$url/$file" -fLO "$url/checksums.txt"

# uses the tar of Windows, because the one of Git Bash does not read a zip
sha256sum --check --ignore-missing checksums.txt \
  && mkdir -p xna-model-viewer \
  && "$WINDIR/System32/tar.exe" -xf "$file" -C xna-model-viewer \
  && ./xna-model-viewer/ModelViewer.exe
```

### Linux

The viewer needs glibc 2.43 or later, which Ubuntu has since 26.04.

```bash
file=xna-model-viewer-linux-x64.tar.gz
url=https://github.com/devpro/xna-model-viewer/releases/latest/download
curl -fLO "$url/$file" -fLO "$url/checksums.txt"

sha256sum --check --ignore-missing checksums.txt \
  && tar -xzf "$file" \
  && ./xna-model-viewer-linux-x64/ModelViewer
```

### Open a model

The viewer takes the path of a file or a folder as an argument.
A file can also be dropped on the window.
On Windows, a double click on a model opens it too, once `ModelViewer.exe` is chosen in **Open with > Choose another app**.
A folder gives one pack for each folder in it.

## Library

A script downloads about 5200 free models, listed with their authors and licenses in [CREDITS.md](CREDITS.md).
It needs Node.js, git and 5 GB, and runs from the folder of the viewer:

```bash
node scripts/download_library.mjs
```

The models go in the `library` folder, which the viewer opens by itself.
A second run only downloads what is missing or has changed.

Any other folder of models that is put in `library` becomes a pack too.

## Showroom

A second program shows what open-source games hold: fifty-nine scenes, with their music, their sounds and an idea of a game for each.
It runs from the source, with the [.NET 10 SDK](https://dotnet.microsoft.com/download), Node.js, git, [Blender](https://www.blender.org/download/) 5.2 or later and about 17 GB:

```bash
node scripts/download_showroom.mjs
dotnet run --project src/Showroom -c Release
```

Only the fourteen scenes from The Cloister to The Branch need Blender, and the other scenes work without it.
The seventeen scenes from The Country Kitchen to The White Coupe compute the light of their author the first time, which takes a minute or two, then keep it in a file.
The window shows the keys, and a game pad does everything too.
**Menu > Picture** goes from Light to Ultra, for a strong graphics card.

## Controls

The window shows the keys that act on the current model.

Input              | Action
-------------------|----------------------------------------------------------------------------------------------------------------------------
Up, Down           | Previous or next model
Page Up, Page Down | Previous or next pack
L                  | Show or hide the list
Click on the list  | Open a pack or a model
Left button, drag  | Turn
Right button, drag | Move
Wheel              | Zoom
R                  | Reset the view
U                  | Change the up axis, for a model that lies down
W, T, G, B         | Wireframe, textures, ground, bones
P                  | Show or hide the parts: point at one to see what it is made of, click to hide it, right click to see it alone
A                  | Show all the parts again
Drag on a shape    | Change the other shapes of the model, such as a smile, under the list of the parts. Right click to give it back to the file
F                  | Find a model by a part of its name, or of the name of its pack
V, Shift + V       | Next or previous version of the model, such as another paint of a car
O                  | Turn slowly around the model, or stop
I                  | Light the model with the lamps of its file, or with the ones of the viewer
N                  | Change the light: evening (dark and warm), night (darker), studio (bright)
M                  | Show the next ingredient of the material: color, normals, metal, roughness, occlusion, emission
Space              | Play or pause the animation, also with the button beside the time
Left, Right        | Pause and move by one frame, or play slowly while the key stays down
S, Shift + S       | Slow down or speed up the animation, from a tenth to four times, also with the buttons beside the speed
Drag on the time   | Go to any moment. A mark on the bar is a pose of the file, and the viewer computes the rest
Tab, Shift + Tab   | Next or previous animation
K                  | Keep the animations of this model for the next ones, or forget them
H                  | Show or hide the help
Escape             | Quit

The light, the speed and the open panels are kept for the next launch, in `%LOCALAPPDATA%\ModelViewer\settings.json` on Windows.

### Animations of another file

Many packs keep the character and its animations in separate files.
Open the character, then the file of animations: the character stays on the screen and plays them.
The two skeletons need the same names of bones, whatever the size of the character.

## Formats

[Assimp](https://github.com/assimp/assimp) reads the files: FBX, glTF, VRM, OBJ, Collada, 3DS, STL, PLY, DirectX `.x`, Quake and more.

A Blender file is better exported to glTF first, because Assimp does not follow the recent versions of its format.

A glTF file can be packed with Draco or meshoptimizer, and store its numbers in fewer bits (`KHR_mesh_quantization`).
Its surfaces are seen from one side or from both, as the file tells.
The other formats always show both.

Images are read in PNG, JPEG, TGA, BMP, PSD, GIF, DDS, WebP and KTX2.
They are found next to the model, or in the `textures` or `materials/textures` folder of a game, up to two folders above.
A model that names no image takes the one with its own name.

Metal and other shiny surfaces reflect the photo of a room.
The materials follow the metal and roughness model of glTF, with normal, occlusion and emissive maps.

Leaves, hair and fences are cut out, also in old formats, where the viewer guesses it from the image.

Older glTF files with a color for the reflections and a gloss are shown too (`KHR_materials_pbrSpecularGlossiness`).

The varnish of a car (clear coat) is a second shiny layer over the paint.

Velvet and other fabrics shine on their edges (sheen).

The colors of a soap bubble or a shell change with the side they are seen from (iridescence).

An animation can also change the materials, such as a color or the place of an image, and make parts and lamps appear or disappear.

Glass bends and blurs what is behind it, takes a deeper color where it is thick, and can split the colors as a prism does.
Another glass behind it is not seen through it.
Brushed metal stretches the highlights along its lines (anisotropy).

Leaves, paper and thin porcelain glow when a lamp is behind them (diffuse transmission).

Skin, wax and milky glass take the color of the light that is scattered inside them (`KHR_materials_scatter`, which is still a draft).

What is not metal can have reflections with their own strength and color (specular).
What glows by itself is limited, and the light close to a lamp too, so that they never dazzle in a dark room.

The lamps of a file are off at first, and the viewer adjusts their strength, as the exposure of a camera does.
Up to eight of them are shown.

These parts of a model are not shown yet: DDS images in BC6H, which hold the light of a scene, and the surfaces of glTF that send the light back to where it comes from,
as a road sign does (retroreflection).

An FBX file older than 2011 must be converted first, see [CONTRIBUTING.md](CONTRIBUTING.md).

## License

The code is under the [MIT license](LICENSE).
The models, the libraries and the photo of the room keep their own license, see [licenses](licenses/README.txt).

The authors of the models and of the photo are in [CREDITS.md](CREDITS.md).
To build the viewer or to change it, see [CONTRIBUTING.md](CONTRIBUTING.md).
