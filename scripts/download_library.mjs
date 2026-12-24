#!/usr/bin/env node
// Downloads free 3D models into the library folder, which the viewer opens by itself.
// Needs only Node.js and git: git verifies every file, because each pack is pinned to a commit.

import { execFile } from 'node:child_process';
import { createHash } from 'node:crypto';
import { cp, mkdir, open, readdir, readFile, rename, rm, writeFile } from 'node:fs/promises';
import { basename, dirname, extname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { promisify } from 'node:util';

const run = promisify(execFile);
const library = join(dirname(dirname(fileURLToPath(import.meta.url))), 'library');
const parallelDownloads = 4;

const kayKit = (name, repository, commit, folders) => ({
  name,
  url: `https://github.com/KayKit-Game-Assets/KayKit-${repository}-1.0`,
  commit,
  // takes one format only, because a pack holds the same models in each of them
  patterns: ['/LICENSE.txt', ...folders.map(folder => `/addons/*/${folder}/`)],
  root: `addons/kaykit_${repository.toLowerCase().replaceAll('-', '_')}`,
  // lists the characters before what they carry, because the viewer sorts by path
  renames: folders.length > 1 ? { Assets: 'Props' } : {},
});

const kenney = (name, repository, commit, folder = 'models') => ({
  name: `Kenney ${name}`,
  url: `https://github.com/KenneyNL/Starter-Kit-${repository}`,
  commit,
  // keeps the page that gives the license of the models, which is not the one of the code
  patterns: ['/README.md', `/${folder}/`, '!*.import', '!*.tres', '!*.tscn', '!collision-*'],
  root: folder,
});

// takes the full kits from a copy, because the site of Kenney has no fixed link to a kit
const kenneyKit = (name, kit, folder) => ({
  name: `Kenney ${name}`,
  url: 'https://github.com/ETdoFresh/kenney.nl',
  commit: '45df48c4d45f8716216b1a9e22df0b69cd9f5932',
  patterns: [`/${kit}/License.txt`, `/${kit}/${folder}/`, '!*.fbx', '!*.mat', '!*.3ds'],
  root: `${kit}/${folder}`,
  copies: [[`${kit}/License.txt`, `${kit}/${folder}/License.txt`]],
});

// gives each animal of 0 A.D. its image, which the game names in a file that no other program reads
// leaves out the dragon, the oldest elephant, the walrus and the whale, whose files Assimp refuses
const animals = {
  animal_boar: 'animal_boar_01.png',
  animal_lion: 'animal_lion.png',
  animal_lioness: 'animal_lioness.png',
  animal_tuna: 'animal_tuna.png',
  bear: 'animal_bear_black.png',
  bear_polar: 'animal_bear_white.png',
  bull_a: 'animal_cattle_black.png',
  camel: 'animal_camel_a.png',
  cattle_female_a: 'animal_cattle_black_and_white.png',
  chicken: 'animal_chicken.dds',
  Croc: 'animal_crocodile.png',
  crow: 'animal_crow.png',
  deer_mesh: 'animal_deer_01.png',
  donkey: 'animal_donkey.dds',
  elephant_african_baby: 'animal-elephant-base-baby.dds',
  elephant_african_bush: 'animal-elephant-base.dds',
  elephant_asian_male: 'animal-elephant-asian-base.png',
  fauna_hippopotamus: 'fauna_hippopotamus_01.png',
  fox: 'animal_fox_arctic.png',
  giraffe_adult: 'animal_giraffe.png',
  giraffe_infant: 'animal_giraffe.png',
  goat: 'animal_goat_grey.png',
  hawk: 'animal_hawk.png',
  muskox: 'animal_muskox.png',
  peacock: 'animal_peacock.png',
  pig: 'animal_pig_01.png',
  rabbit_01: 'animal_rabbit_04.png',
  rhino: 'animal_rhino.png',
  seagull: 'animal_seagull.png',
  shark: 'animal_shark.dds',
  sheep: 'animal_sheep_a.dds',
  tiger: 'animal_tiger.png',
  wildebeest_adult: 'animal_wildebeest.dds',
  wolf: 'animal_wolf_white.png',
  zebra: 'animal_zebra.dds',
  zebu: 'animal_zebu.png',
};
const animalArt = 'binaries/data/mods/public/art';
const animalModels = `${animalArt}/meshes/skeletal`;
const animalImages = `${animalArt}/textures/skins/skeletal`;

// gives each game of the XNA archive its models and its images
const xnaGames = {
  'Spacewar_4_0/Content/Models': 'Spacewar/models',
  'Spacewar_4_0/Content/Textures': 'Spacewar/textures',
  'XNA-4-Racing-Game-Kit-master/RacingGameWindows1/RacingGame/RacingGameContent/Models': 'Racing Game/models',
  'XNA-4-Racing-Game-Kit-master/RacingGameWindows1/RacingGame/RacingGameContent/Textures': 'Racing Game/textures',
};

// names the models of the Godot demos, because several of their files have the same name
const godotDemos = {
  'ik/model/godot_battle_bot.dae': 'battle bot.dae',
  'kinematic_character/models/mushroom.glb': 'mushroom.glb',
  'platformer/enemy/enemy.glb': 'platformer enemy.glb',
  'platformer/player/player.glb': 'platformer player.glb',
  'ragdoll_physics/characters/mannequiny.glb': 'mannequiny.glb',
  'squash_the_creeps/art/mob.glb': 'creep.glb',
  'squash_the_creeps/art/player.glb': 'creep hunter.glb',
  'truck_town/vehicles/meshes/meshes.glb': 'trucks.glb',
};

const shooterModels = ['player/model/player.glb', 'enemies/red_robot/model/red_robot.glb', 'level/forklift/flying_forklift.glb',
  ...['core', 'props', 'structure'].map(name => `level/geometry/models/${name}.glb`)];

const strideModels = [
  ['samples/Games/SpaceEscape/Resources/model', 'Space Escape'],
  ['samples/Templates/Packs/mannequinModel/Resources', 'Mannequin'],
  ['samples/Templates/Packs/PrototypingBlocks/Resources', 'Blocks'],
  ['samples/Templates/Packs/SamplesAssetPackage/Resources', 'Props'],
  ['sources/data/tests/knight/scenes', 'Knight'],
  ['sources/data/tests/knight/sourceimages', 'Knight/textures'],
  ['sources/data/tests/megalodon', 'Megalodon'],
];

async function listFiles(folder, extension) {
  const entries = await readdir(folder, { recursive: true, withFileTypes: true });
  return entries.filter(entry => entry.isFile() && entry.name.toLowerCase().endsWith(extension)).map(entry => join(entry.parentPath, entry.name));
}

// turns the .obj files whose top is Z, because this format does not tell it and the viewer takes Y
async function turnUp(clone, content) {
  for (const file of await listFiles(content, '.obj')) {
    // reads each byte as a letter, so that the other lines stay the same whatever their encoding
    const text = await readFile(file, 'latin1');
    await writeFile(file, text.replace(/^(vn?[ \t]+)(\S+)[ \t]+(\S+)[ \t]+(\S+)/gm,
      (_, start, x, y, z) => `${start}${x} ${z} ${y.startsWith('-') ? y.slice(1) : `-${y}`}`), 'latin1');
  }
}

// reads a material of Godot, and gives the same one for glTF
function readGodotMaterial(text, addTexture) {
  const images = Object.fromEntries([...text.matchAll(/^\[ext_resource type="Texture2D".* path="res:\/\/([^"]+)" id="([^"]+)"/gm)].map(match => [match[2], match[1]]));
  const values = Object.fromEntries([...text.matchAll(/^(\w+) = (.+)$/gm)].map(match => [match[1], match[2].trim()]));
  const number = (name, fallback) => values[name] === undefined ? fallback : Number(values[name]);
  // brings the colors to the linear ones of glTF, but not the alpha
  const color = (name, fallback) => (values[name]?.match(/[\d.]+(?:e-?\d+)?/g)?.map(Number) ?? fallback).map((value, i) => i < 3 ? value ** 2.2 : value);
  const texture = name => {
    const image = images[values[name]?.match(/ExtResource\("([^"]+)"\)/)?.[1]];
    return image && { index: addTexture(image) };
  };
  const isOn = name => values[name] === 'true';
  const emissiveTexture = isOn('emission_enabled') ? texture('emission_texture') : undefined;
  return {
    pbrMetallicRoughness: {
      baseColorFactor: color('albedo_color', [1, 1, 1, 1]),
      baseColorTexture: texture('albedo_texture'),
      metallicFactor: number('metallic', 0),
      roughnessFactor: number('roughness', 1),
      // holds the roughness and the metal in the same places as glTF
      metallicRoughnessTexture: texture('roughness_texture'),
    },
    normalTexture: isOn('normal_enabled') && texture('normal_texture') ? { ...texture('normal_texture'), scale: number('normal_scale', 1) } : undefined,
    occlusionTexture: isOn('ao_enabled') ? texture('ao_texture') : undefined,
    emissiveTexture,
    emissiveFactor: !isOn('emission_enabled') ? undefined : emissiveTexture ? [1, 1, 1] : color('emission', [0, 0, 0]).slice(0, 3),
    alphaMode: number('transparency', 0) > 0 ? 'BLEND' : 'OPAQUE',
    doubleSided: number('cull_mode', 0) === 2,
  };
}

// gives the models of a Godot game their materials, which the game keeps in files of its own
async function addGodotMaterials(clone, content) {
  const materials = new Map();
  for (const file of await listFiles(clone, '.tres')) {
    const text = await readFile(file, 'utf8');
    // follows the name of the file, because the one inside is not always the one of the model
    if (text.includes('type="StandardMaterial3D"')) {
      materials.set(basename(file, '.tres'), text);
    }
  }

  const used = new Set();
  for (const file of await listFiles(content, '.glb')) {
    const data = await readFile(file);
    const end = 20 + data.readUInt32LE(12);
    const model = JSON.parse(data.toString('utf8', 20, end));
    const addTexture = image => {
      used.add(image);
      model.images ??= [];
      model.textures ??= [];
      const uri = `textures/${encodeURIComponent(basename(image))}`;
      let source = model.images.findIndex(entry => entry.uri === uri);
      if (source < 0) {
        source = model.images.push({ uri }) - 1;
      }

      const index = model.textures.findIndex(entry => entry.source === source);
      return index < 0 ? model.textures.push({ source }) - 1 : index;
    };
    model.materials = model.materials?.map(({ name }) => ({ name, ...materials.has(name) && readGodotMaterial(materials.get(name), addTexture) }));

    const text = Buffer.from(JSON.stringify(model));
    // fills the end with spaces, because each part of a .glb has a size that is a multiple of four
    const json = Buffer.concat([text, Buffer.alloc(-text.length & 3, ' ')]);
    const head = Buffer.from(data.subarray(0, 20));
    head.writeUInt32LE(20 + json.length + data.length - end, 8);
    head.writeUInt32LE(json.length, 12);
    await writeFile(file, Buffer.concat([head, json, data.subarray(end)]));
  }

  for (const image of used) {
    await cp(join(clone, image), join(content, 'textures', basename(image)));
  }
}

const packs = [
  kayKit('Adventurers', 'Character-Pack-Adventures', '672074b73ba276876a19e8816ecdc5241817ab47', ['Characters/gltf', 'Assets/gltf']),
  kayKit('Skeletons', 'Character-Pack-Skeletons', '15b62b9bad122f72926c10fb14d622c73819fa54', ['Characters/gltf', 'Assets/gltf']),
  kayKit('City', 'City-Builder-Bits', '63976910ca04d16f0fc531b9c614244be8128713', ['Assets/gltf']),
  kayKit('Dungeon', 'Dungeon-Remastered', 'b0ca9bd96a8072ab36a3a5464f00ed1e06a16d07', ['Assets/gltf']),
  kayKit('Furniture', 'Furniture-Bits', '96d5930a8dbdb363409bbc2d3341718b00e17c9c', ['Assets/gltf']),
  kayKit('Halloween', 'Halloween-Bits', '6dc69bf6b2fa766a985754f35ec6a0324090e6c6', ['Assets/gltf']),
  kayKit('Medieval', 'Medieval-Hexagon-Pack', '84fa4e91af6a88989be7c99e0891cede11f2ca38', ['Assets/gltf']),
  kayKit('Prototype', 'Prototype-Bits', 'bb159596f4f5106b663741d002c8eb45c80c0f41', ['Assets/gltf']),
  kayKit('Restaurant', 'Restaurant-Bits', '153c8a7535b48237854cb54ff6890679f8c574d1', ['Assets/gltf']),
  kayKit('Space base', 'Space-Base-Bits', '6dfbcac9927d06283752c4defd4882cfe0d29666', ['Assets/gltf']),
  {
    name: 'glTF samples',
    url: 'https://github.com/KhronosGroup/glTF-Sample-Assets',
    commit: '6927e3f720516e33929f0361d564a2c075f4b3d2',
    // keeps the license of each model next to it, because they differ
    patterns: ['/Models/*/glTF-Binary/', '/Models/*/LICENSE.md', '/Models/MeshoptCubeTest/glTF-Meshopt/',
      // are not there as a single file
      ...['AnimatedCube', 'AnimatedTriangle', 'BoomBoxWithAxes', 'Box With Spaces', 'Cameras', 'Cube', 'EnvironmentTest', 'FlightHelmet',
        'IridescenceDielectricSpheres', 'IridescenceMetallicSpheres', 'MandarinOrange', 'MeshPrimitiveModes', 'MultipleScenes', 'PrimitiveModeNormalsTest',
        'SciFiHelmet', 'SheenCloth', 'SimpleMaterial', 'SimpleMeshes', 'SimpleMorph', 'SimpleSkin', 'SimpleSparseAccessor', 'SimpleTexture', 'Sponza',
        'StainedGlassLamp', 'Suzanne', 'TextureTransformTest', 'Triangle', 'TriangleWithoutIndices', 'TwoSidedPlane'].map(name => `/Models/${name}/glTF/`)],
    root: 'Models',
  },
  {
    name: 'DirectX samples',
    url: 'https://github.com/walbourn/directx-sdk-samples',
    commit: '1ad8f0f6a3e4d9be7e54ca52640ac12b6565ab0c',
    // takes the folders with a model that Assimp reads, and leaves out the copies in the format of the samples
    patterns: ['/LICENSE', ...['CloudBox', 'IslandScene', 'Lobby', 'SubD10', 'Tiger', 'Tiny', 'trees'].map(name => `/Media/${name}/`), '!*.sdkmesh'],
    root: 'Media',
  },
  {
    name: 'Xbox samples',
    url: 'https://github.com/microsoft/Xbox-GDK-Samples',
    commit: 'b1e77b6ac10f95b07296025fda171ca2ddc42dbe',
    patterns: ['/LICENSE', '/Media/GLTF/RampagingTRex/'],
    root: 'Media/GLTF',
  },
  kenney('arena', 'Basic-Scene', 'a6927e66ff8dd8e173660ce4825abe773c65f683', 'sample/Mini Arena/Models'),
  kenney('city', 'City-Builder', '4535092b740b378b700efd9df9e27a631815b84a'),
  kenney('platformer', '3D-Platformer', '3fa8a04b1c01ab23db43123d4ce814a34c3fc7f0'),
  kenney('racing', 'Racing', '2f2e5f2646dda89cb21d4e8539bab60c6e955dc8'),
  kenney('shooter', 'FPS', '185fd2326d74a5cf858cffc616f87cf9696f9cc0'),
  {
    name: 'Babylon.js',
    url: 'https://github.com/BabylonJS/Assets',
    commit: '45ed004fdd76b7291b6ce89c511554ecd1ca1eb5',
    patterns: ['/LICENSE', '/README.md',
      ...['D20_Animation', 'ExplodingBarrel', 'HVGirl', 'aerobatic_plane', 'alien', 'clothFolds', 'emoji_heart', 'fish',
        'haunted_house', 'holiday2021', 'octopus_customRig', 'pumpkinBucketCarved', 'seagulf', 'shark', 'solar_system', 'toast_acrobatics', 'ufo'].map(name => `/meshes/${name}.glb`),
      ...['Buildings', 'DiligentKitchen', 'Lee-Perry-Smith-Head', 'Marble', 'TrailMeshSpell', 'harvard-yenching', 'pirateFort',
        'vintageDeskFan'].map(name => `/meshes/${name}/`),
      '/meshes/Buggy/glTF/', '/meshes/Georgia-Tech-Dragon/dragonUV.glb', '/meshes/Georgia-Tech-Dragon/licence.txt',
      '/meshes/graveYardPack/*/*.glb', '/meshes/villagePack/*/*.glb', '!*.babylon',
    ],
    root: 'meshes',
  },
  {
    name: 'model-viewer',
    url: 'https://github.com/google/model-viewer',
    commit: '51288e9b4c76e279e79930b3245aa37276e7525a',
    // leaves out the models that cannot be shared freely
    patterns: ['/packages/shared-assets/ATTRIBUTIONS.md', ...['Astronaut', 'RobotExpressive', 'shishkebab'].map(name => `/packages/shared-assets/models/${name}.glb`)],
    root: 'packages/shared-assets',
  },
  {
    name: 'VRM avatars',
    url: 'https://github.com/vrm-c/vrm-specification',
    commit: '94e82dd346fa6cf0337c4421728640e5252dd38e',
    patterns: ['Seed-san', 'VRM1_Constraint_Twist_Sample'].flatMap(name => [`/samples/${name}/README.md`, `/samples/${name}/vrm/`]),
    root: 'samples',
  },
  {
    name: '0 A.D. animals',
    url: 'https://github.com/0ad/0ad',
    commit: '61a3b9507d974084e6badb88a0826bd89a6d5b8b',
    patterns: [`/${animalArt}/LICENSE.txt`,
      ...Object.keys(animals).map(model => `/${animalModels}/${model}.dae`),
      ...new Set(Object.values(animals).map(image => `/${animalImages}/${image}`))],
    root: animalModels,
    copies: [[`${animalArt}/LICENSE.txt`, `${animalModels}/LICENSE.txt`],
      ...Object.entries(animals).map(([model, image]) => [`${animalImages}/${image}`, `${animalModels}/${model}${extname(image)}`])],
  },
  {
    name: 'Xonotic',
    url: 'https://github.com/xonotic/xonotic-data.pk3dir',
    commit: '71039905714b83467fc01e12fc5e7c4d5b97d1db',
    // leaves out the simpler copies for the distance, and the images that only the game combines
    patterns: ['/models/player/*.iqm', '!*_lod?.iqm',
      // leaves out the other weapons, which are in another format than their name tells
      ...['campingrifle', 'fireball', 'hagar', 'hlac', 'hookgun', 'minelayer', 'nex', 'ok_shotgun', 'porto', 'seeker', 'shotgun', 'tuba', 'uzi']
        .map(name => `/models/weapons/g_${name}.md3`),
      ...['erebus', 'gak', 'gakarmor', 'ignis', 'ignishead', 'megaerebus', 'nyx', 'pyria', 'pyriahair', 'seraphina', 'shadowhead', 'umbra',
        'sniperrifle', 'fireball', 'hagar', 'hlac_*', 'hookgun', 'minelayer', 'nexgun', 'weapons/ok_shotgun', 'portalgun', 'seeker', 'shotgun2',
        'shotgun_sight', 'tuba', 'uzi']
        .flatMap(name => [`/textures/${name}.tga`, `/textures/${name}.jpg`]),
      ...['norm', 'gloss', 'glow', 'reflect', 'shirt', 'pants', 'luma', 'simple'].map(use => `!*_${use}.*`)],
    root: 'models',
    copies: [['textures', 'models/textures']],
  },
  {
    name: 'FlightGear',
    url: 'https://gitlab.com/flightgear/fgdata',
    commit: '0a8a21f520c7939b44eb23ab0dd8641b8126baf1',
    patterns: ['/LICENSE.md', ...['Aircraft', 'Maritime/Civilian', 'Maritime/Military', 'Transport'].map(name => `/Models/${name}/`), '!*.xml',
      // are a lamp and ropes, which are nothing alone
      '!strobe.*', '!towropes.*'],
    root: 'Models',
  },
  {
    name: 'Polygonal Mind',
    url: 'https://github.com/ToxSam/cc0-models-Polygonal-Mind',
    commit: '56db2d4088512531a070d0bf3eb9d284d077528d',
    patterns: ['/License.md', '/README.md', '/projects/'],
    root: 'projects',
    copies: [['License.md', 'projects/LICENSE.md']],
  },
  {
    name: 'NASA',
    url: 'https://github.com/nasa/NASA-3D-Resources',
    commit: '11ebb4ee043715aefbba6aeec8a61746fad67fa7',
    // leaves out the files for 3D printers, which take 2 GB and have no color
    patterns: ['/README.md', '/3D Models/**/*.glb'],
    root: '3D Models',
  },
  {
    name: 'XNA games',
    url: 'https://github.com/SimonDarksideJ/XNAGameStudio',
    commit: 'd1f023ea170fa758270d7aa9ddb26efd4f3bcf93',
    patterns: ['/Samples/Spacewar_4_0/Microsoft Permissive License.rtf', ...Object.keys(xnaGames).map(folder => `/Samples/${folder}/`),
      // are in a version of FBX that Assimp refuses
      '!*.fbx'],
    root: 'models',
    copies: [['Samples/Spacewar_4_0/Microsoft Permissive License.rtf', 'models/LICENSE.rtf'],
      ...Object.entries(xnaGames).map(([from, to]) => [`Samples/${from}`, `models/${to}`])],
  },
  {
    name: 'Gazebo',
    url: 'https://github.com/osrf/gazebo_models',
    commit: '8163eb4b5e7e21985c6591d1c0bfb56468c0093f',
    patterns: ['/LICENSE', '/*/meshes/', '/*/materials/textures/', '!*.stl', '!*.STL',
      // are in many files, which only the simulator puts together
      ...['cessna', 'pr2', 'r2_description', 'robonaut', 'ur10'].flatMap(name => [`!/${name}/meshes/`, `!/${name}/materials/textures/`]),
      // name an image that is not there, which Assimp refuses
      '!/*_part/meshes/'],
    root: '.',
    fix: turnUp,
  },
  {
    name: 'Godot shooter',
    url: 'https://github.com/godotengine/tps-demo',
    commit: 'a82f15448e9b015440d3bbdf5e10801b260c4e9f',
    // leaves out the lamps and the flashes, which are nothing alone
    patterns: ['/LICENSE.md', ...shooterModels.map(file => `/${file}`), '/player/**/*.tres', '/enemies/**/*.tres', '/level/**/*.tres',
      '/player/textures/*.png', '/enemies/red_robot/textures/*.png', '/level/forklift/*.png', '/level/textures/**/*.png'],
    root: 'models',
    copies: shooterModels.map(file => [file, `models/${basename(file)}`]),
    fix: addGodotMaterials,
  },
  {
    name: 'Godot demos',
    url: 'https://github.com/godotengine/godot-demo-projects',
    commit: '64e8cd6dd1495acf1dfa1461d632b9b18abeab0e',
    patterns: ['/LICENSE.md', ...Object.keys(godotDemos).map(file => `/3d/${file}`)],
    root: 'models',
    copies: Object.entries(godotDemos).map(([from, to]) => [`3d/${from}`, `models/${to}`]),
  },
  {
    name: 'GDQuest',
    url: 'https://github.com/gdquest-demos/godot-4-3D-Characters',
    commit: 'e825f67326ee3b26fdd10becb04514548755a0fc',
    patterns: ['/LICENSE', '/src/addons/*/model/*.glb'],
    root: 'src/addons',
  },
  {
    name: 'PlayCanvas',
    url: 'https://github.com/playcanvas/engine',
    commit: '1af35200391ce85038aef6825b85ead06b0635a2',
    // takes only the models that come with a license, and not the ones of the glTF samples
    patterns: ['apartment', 'bench_wooden_01', 'carbon-sphere', 'cat', 'catapult', 'chess-board', 'dry-sand-terrain', 'fps-map', 'house', 'jet-fighter',
      'laboratory', 'love', 'low-poly-tree', 'MosquitoInAmber', 'pbr-house', 'portal', 'robot-arm', 'stanford-dragon', 'terrain', 'tropical-island', 'vr-gallery']
      .flatMap(name => ['glb', 'txt', 'credits.txt'].map(extension => `/examples/assets/models/${name}.${extension}`)),
    root: 'examples/assets/models',
  },
  {
    name: 'three.js',
    url: 'https://github.com/mrdoob/three.js',
    commit: '0fe7e6bb91025073059da5e532e569a2e0f377a0',
    // takes only the models that tell their license, in the file or next to it
    patterns: [...['LittlestTokyo', 'PrimaryIonDrive', 'bath_day', 'nemetona', 'space_ship_hallway', 'steampunk_camera', 'venice_mask'].map(name => `${name}.glb`),
      'Flower/', 'Nefertiti/'].map(name => `/examples/models/gltf/${name}`),
    root: 'examples/models/gltf',
  },
  {
    name: 'WebXR controllers',
    url: 'https://github.com/immersive-web/webxr-input-profiles',
    commit: 'f4992299601614adbfefd398dc8e281556bb7444',
    patterns: ['/packages/assets/LICENSE.md', '/packages/assets/profiles/**/*.glb'],
    root: 'packages/assets/profiles',
    copies: [['packages/assets/LICENSE.md', 'packages/assets/profiles/LICENSE.md']],
  },
  {
    name: 'WebXR scenes',
    url: 'https://github.com/immersive-web/webxr-samples',
    commit: '6d548461574f733e2d0578deb32b6f0387735dab',
    patterns: ['camp', 'cave', 'cube-room', 'garage', 'headset', 'home-theater', 'space', 'stereo', 'sunflower'].map(name => `/media/gltf/${name}/`).concat('!*.blend'),
    root: 'media/gltf',
  },
  {
    name: 'Old formats',
    url: 'https://github.com/assimp/assimp',
    commit: 'b4af70c194cb7a8d35a3f32e8fe464c28e9a6809',
    patterns: ['/LICENSE', ...['3DS', 'B3D', 'Collada', 'FBX', 'MD2', 'MD5', 'MS3D', 'OBJ', 'PLY', 'SMD', 'STL', 'X'].map(name => `/test/models/${name}/`),
      // leaves out the files that are damaged on purpose, to test Assimp
      '!invalid/', '!malformed*'],
    root: 'test/models',
  },
  kenneyKit('3D roads', 'kenney_3droadpack_updated', 'Models/gLTF'),
  kenneyKit('buildings', 'kenney_modularbuildings_updated', 'Models/glTF'),
  kenneyKit('cars', 'carkit_v1.4', 'Models/GLTF format'),
  kenneyKit('castle', 'castle-kit-1.0', 'Models'),
  kenneyKit('fantasy town', 'fantasy-town-kit-1.0', 'Models/GLTF format'),
  kenneyKit('food', 'foodKit_v1.2', 'Models/GLTF format'),
  kenneyKit('furniture', 'furniturekit_updated', 'Models/GLTF format'),
  kenneyKit('graveyard', 'kenney_graveyardkit_3', 'Models/GLTF format'),
  kenneyKit('hexagons', 'kenney_hexagonkit_1', 'Models/GLTF format'),
  kenneyKit('holidays', 'kenney_holidaypack', 'Models/GLTF format'),
  kenneyKit('minigolf', 'minigolf-kit-2.0', 'Models/GLTF format'),
  kenneyKit('nature', 'kenney_natureKit_2.1', 'Models/GLTF format'),
  kenneyKit('pirates', 'kenney_piratekit_1.1', 'Models/glTF format'),
  kenneyKit('platforms', 'kenney_platformerkit', 'Models/GLTF format'),
  kenneyKit('race tracks', 'kenney_racingkit2', 'Models/GLTF format'),
  kenneyKit('space', 'space-kit-1.0', 'Models'),
  kenneyKit('tower defense', 'tower-defense-kit-1', 'Models/GLTF format'),
  kenneyKit('watercraft', 'kenney_watercraft_updated', 'Models/glTF'),
  {
    name: 'Stride',
    url: 'https://github.com/stride3d/stride',
    commit: 'ab43b334a7fe8c10fc449cc364de8fe3ff2f0ead',
    patterns: ['/LICENSE.md', ...strideModels.map(([from]) => `/${from}/`), '!*.max', '!/sources/**/mannequinModel.fbx'],
    root: 'models',
    copies: [
      ...strideModels.map(([from, to]) => [from, `models/${to}`]),
      // gives the images the names that the models ask for
      ...[['normalmapUpper', 'Upper [Normal]'], ['normalmapLower', 'Lower [Normal]'], ['normalmapMachinegun', 'Machinegun[Normal]']].map(([from, to]) =>
        [`samples/Templates/Packs/mannequinModel/Resources/Textures/${from}.png`, `models/Mannequin/Textures/${to}.png`]),
    ],
    lfs: 'https://media.githubusercontent.com/media/stride3d/stride',
  },
];

// changes with the list of files too, so that an edit of this script updates the library
const getVersion = pack => [
  pack.commit, ...pack.patterns, JSON.stringify(pack.renames ?? {}), ...(pack.copies ?? []).map(String), ...pack.fix ? [String(pack.fix)] : [],
].join('\n');

async function isCurrent(pack) {
  try {
    return (await readFile(join(library, pack.name, '.version'), 'utf8')) === getVersion(pack);
  } catch {
    return false;
  }
}

// replaces each pointer of Git LFS by its file, so that nobody has to install Git LFS
// verifies the file, because git only verifies the pointer
async function downloadLargeFiles(pack, clone, files) {
  const queue = [...files];
  await Promise.all(Array.from({ length: parallelDownloads }, async () => {
    for (let file = queue.shift(); file; file = queue.shift()) {
      const handle = await open(join(clone, file));
      const { buffer, bytesRead } = await handle.read(Buffer.alloc(200), 0, 200, 0).finally(() => handle.close());
      const hash = buffer.toString('latin1', 0, bytesRead).match(/^version https:\/\/git-lfs[^\n]*\noid sha256:([0-9a-f]{64})\n/)?.[1];
      if (!hash) {
        continue;
      }

      const data = await fetchVerified(`${pack.lfs}/${pack.commit}/${file.split('/').map(encodeURIComponent).join('/')}`, hash);
      await writeFile(join(clone, file), data);
    }
  }));
}

async function fetchVerified(url, hash) {
  const response = await fetch(url);
  if (!response.ok) {
    throw new Error(`${url} gives the status ${response.status}`);
  }

  const data = Buffer.from(await response.arrayBuffer());
  if (createHash('sha256').update(data).digest('hex') !== hash) {
    throw new Error(`${url} does not have the expected SHA256`);
  }

  return data;
}

async function download(pack) {
  if (await isCurrent(pack)) {
    console.log(`${pack.name}: already there`);
    return;
  }

  const clone = join(library, `.${pack.name}.download`);
  const target = join(library, pack.name);
  // keeps the pointers of Git LFS even where it is installed, so that every computer does the same
  const env = { ...process.env, GIT_LFS_SKIP_SMUDGE: '1' };
  const git = (...args) => run('git', ['-C', clone, ...args], { maxBuffer: 64 * 1024 * 1024, env });
  console.log(`${pack.name}: downloading`);
  await rm(clone, { recursive: true, force: true });
  await mkdir(clone, { recursive: true });
  try {
    await git('init', '--quiet');
    await git('config', 'core.longpaths', 'true');
    // keeps the bytes of the files, because a changed line ending breaks some formats
    await git('config', 'core.autocrlf', 'false');
    await git('remote', 'add', 'origin', pack.url);
    await git('sparse-checkout', 'set', '--no-cone', ...pack.patterns);
    // asks for the list of the files only, then the checkout downloads the ones that match
    await git('fetch', '--quiet', '--depth', '1', '--filter=blob:none', 'origin', pack.commit);
    await git('checkout', '--quiet', pack.commit);

    const content = join(clone, pack.root);
    const { stdout } = await git('ls-files', '-t');
    // keeps the license next to the models
    for (const file of stdout.split('\n').filter(line => /^H (LICENSE|README)(\.\w+)?$/.test(line)).map(line => line.slice(2))) {
      // is there already when the whole repository is the pack
      if (content !== join(clone)) {
        await cp(join(clone, file), join(content, file));
      }
    }

    if (pack.lfs) {
      const { stdout: names } = await git('ls-files', '-t', '-z');
      await downloadLargeFiles(pack, clone, names.split('\0').filter(line => line.startsWith('H ')).map(line => line.slice(2)));
    }

    // comes before the renames, because it can take a file from outside of the models
    for (const [from, to] of pack.copies ?? []) {
      await cp(join(clone, from), join(clone, to), { recursive: true });
    }

    await pack.fix?.(clone, content);

    for (const [from, to] of Object.entries(pack.renames ?? {})) {
      await rename(join(content, from), join(content, to));
    }

    if (content === join(clone)) {
      await rm(join(clone, '.git'), { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
    }

    await writeFile(join(content, '.version'), getVersion(pack));
    // replaces the pack at the end, so that a download that stops leaves nothing half done
    await rm(target, { recursive: true, force: true });
    await rename(content, target);
    console.log(`${pack.name}: done`);
  } finally {
    // tries again, because an antivirus can hold a new file for a moment on Windows
    await rm(clone, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
  }
}

await mkdir(library, { recursive: true });
const queue = [...packs];
let failures = 0;
await Promise.all(Array.from({ length: parallelDownloads }, async () => {
  for (let pack = queue.shift(); pack; pack = queue.shift()) {
    try {
      await download(pack);
    } catch (error) {
      failures++;
      console.error(`${pack.name}: failed, ${error.stderr?.trim() || error.message}`);
    }
  }
}));

if (failures > 0) {
  console.error('Run the command again to retry: the packs that are done are kept.');
  process.exitCode = 1;
} else {
  console.log(`\nThe library is ready in ${library}\nStart the viewer: dotnet run --project src/ModelViewer`);
}
