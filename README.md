# XNA Model Viewer

[![CI](https://github.com/devpro/xna-model-viewer/actions/workflows/ci.yaml/badge.svg?branch=main)](https://github.com/devpro/xna-model-viewer/actions/workflows/ci.yaml)

![An animated character in the viewer](screenshot.png)

Opens a 3D model and shows it, with its materials, skeleton and animations.
It started in 2008 with the XNA Framework, and now runs on [MonoGame](https://monogame.net/).

![A car, a skull, a lamp, a lion, flowers in glass and a silk pouf in the viewer](gallery.png)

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

A file can also be dropped on the window.
A folder gives one pack for each folder in it.

## Library

The script puts the models in `library`, which git ignores.
A second run only downloads what is missing or has changed.

Pack                                 | Author                                                                           | License
-------------------------------------|----------------------------------------------------------------------------------|---------------------------------------------
Adventurers to Space base (10 packs) | [Kay Lousberg](https://kaylousberg.com), KayKit                                  | CC0
glTF samples                         | [Khronos Group](https://github.com/KhronosGroup/glTF-Sample-Assets) and others   | One for each model, in its `LICENSE.md`
DirectX samples                      | [Microsoft](https://github.com/walbourn/directx-sdk-samples)                     | MIT
Xbox samples                         | [Microsoft](https://github.com/microsoft/Xbox-GDK-Samples)                       | MIT
Kenney arena to shooter (5 packs)    | [Kenney](https://kenney.nl)                                                      | CC0
Kenney 3D roads to watercraft (18)   | [Kenney](https://kenney.nl), [copy](https://github.com/ETdoFresh/kenney.nl)      | CC0
Babylon.js                           | [Babylon.js](https://github.com/BabylonJS/Assets) and others                     | CC-BY 4.0, or the one next to the model
model-viewer                         | See its `ATTRIBUTIONS.md`                                                        | CC-BY or CC0
VRM avatars                          | VirtualCast and [pixiv](https://github.com/vrm-c/vrm-specification)              | VRM Public License 1.0
0 A.D. animals                       | [Wildfire Games](https://play0ad.com)                                            | CC-BY-SA 3.0
Xonotic                              | [Team Xonotic](https://xonotic.org)                                              | [GPL 3.0 or later](https://github.com/xonotic/xonotic/blob/master/COPYING)
FlightGear                           | [FlightGear](https://www.flightgear.org)                                         | GPL 2.0
Polygonal Mind                       | [Polygonal Mind](https://github.com/ToxSam/cc0-models-Polygonal-Mind)            | CC0
NASA                                 | [NASA](https://github.com/nasa/NASA-3D-Resources)                                | Free and without copyright, see its `README.md`
XNA games                            | [Microsoft and others](https://github.com/SimonDarksideJ/XNAGameStudio)          | Ms-PL (Spacewar), free to use and share (Racing Game)
Stride                               | [Stride](https://github.com/stride3d/stride)                                     | MIT
Gazebo                               | [Open Robotics](https://github.com/osrf/gazebo_models) and others                | CC-BY 3.0
Godot shooter                        | [Juan Linietsky and Fernando Calabró](https://github.com/godotengine/tps-demo)   | CC-BY 3.0
Godot demos                          | [Godot Engine](https://github.com/godotengine/godot-demo-projects)               | MIT
GDQuest                              | [GDQuest](https://github.com/gdquest-demos/godot-4-3D-Characters)                | CC-BY-NC-SA 4.0, not for commercial use
PlayCanvas                           | See the text next to each model                                                  | CC-BY 4.0, some not for commercial use
three.js                             | See the file of each model, or its `README.md`                                   | CC0 or CC-BY 4.0, some not for commercial use
WebXR controllers                    | [Amazon and others](https://github.com/immersive-web/webxr-input-profiles)       | MIT
WebXR scenes                         | See the `ATTRIBUTION.md` of each model                                           | CC-BY 3.0
Old formats                          | [Assimp](https://github.com/assimp/assimp/tree/master/test/models) test files    | See the notes next to the models

Any other folder of models that is put in `library` becomes a pack too.

## Controls

The window shows the keys that act on the current model.

Input               | Action
--------------------|----------------------------------------
Up, Down            | Previous or next model
Page Up, Page Down  | Previous or next pack
L                   | Show or hide the list
Click on the list   | Open a pack or a model
Left button, drag   | Turn
Right button, drag  | Move
Wheel               | Zoom
R                   | Reset the view
U                   | Change the up axis, for a model that lies down
W, T, G, B          | Wireframe, textures, ground, bones
P                   | Show or hide the parts: point at one to see what it is made of, click to hide it, right click to see it alone
A                   | Show all the parts again
Drag on a shape     | Change the other shapes of the model, such as a smile, under the list of the parts. Right click to give it back to the file
F                   | Find a model by a part of its name, or of the name of its pack
V, Shift + V        | Next or previous version of the model, such as another paint of a car
O                   | Turn slowly around the model, or stop
I                   | Light the model with the lamps of its file, or with the ones of the viewer
N                   | Change the light: evening (dark and warm), night (darker), studio (bright)
M                   | Show the next ingredient of the material: color, normals, metal, roughness, occlusion, emission
Space               | Play or pause the animation, also with the button beside the time
Left, Right         | Pause and move by one frame, or play slowly while the key stays down
S, Shift + S        | Slow down or speed up the animation, from a tenth to four times, also with the buttons beside the speed
Drag on the time    | Go to any moment. A mark on the bar is a pose of the file, and the viewer computes the rest
Tab, Shift + Tab    | Next or previous animation
K                   | Keep the animations of this model for the next ones, or forget them
H                   | Show or hide the help
Escape              | Quit

The light, the speed and the open panels are kept for the next launch, in `%LOCALAPPDATA%\ModelViewer\settings.json` on Windows.

### Animations of another file

Many packs keep the character and its animations in separate files.
Open the character, then the file of animations: the character stays on the screen and plays them.
The two skeletons need the same names of bones, whatever the size of the character.

## Formats

[Assimp](https://github.com/assimp/assimp) reads the files: FBX, glTF, VRM, OBJ, Collada, 3DS, STL, PLY, DirectX `.x`, Quake and more.
A Blender file is better exported to glTF first, because Assimp does not follow the recent versions of its format.
A glTF file can be packed with Draco or meshoptimizer, and store its numbers in fewer bits (`KHR_mesh_quantization`).
Its surfaces are seen from one side or from both, as the file tells. The other formats always show both.
Images are read in PNG, JPEG, TGA, BMP, PSD, GIF, DDS, WebP and KTX2.
They are found next to the model, or in the `textures` or `materials/textures` folder of a game, up to two folders above.
A model that names no image takes the one with its own name.

Metal and other shiny surfaces reflect the photo of a room, [Photo Studio Loft Hall](https://polyhaven.com/a/photo_studio_loft_hall) by Sergej Majboroda (CC0).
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
The lamps of a file are off at first, and the viewer adjusts their strength, as the exposure of a camera does. Up to eight of them are shown.

These parts of a model are not shown yet: DDS images in BC6H, which hold the light of a scene, and the surfaces of glTF that send the light back to where it comes from, as a road sign does (retroreflection).
An FBX file older than 2011 must be converted first, see [CONTRIBUTING.md](CONTRIBUTING.md).

## License

The code is under the [MIT license](LICENSE).
The models, the libraries and the photo of the room keep their own license, see [licenses](licenses/README.txt).

The models of the gallery are by Eric Chadwick and Darmstadt Graphics Group (car, CC-BY 4.0), Vladimir Petkovic (skull, CC0),
Darmstadt Graphics Group (lamp, CC-BY 4.0), [Wildfire Games](http://www.wildfiregames.com/) (lion, [CC-BY-SA 3.0](http://creativecommons.org/licenses/by-sa/3.0/)),
Eric Chadwick and Rico Cilliers (flowers, CC0), Eric Chadwick and Wayfair (pouf, CC-BY 4.0).
