#!/usr/bin/env node
// Downloads parts of open source games into the showroom folder, which the showroom turns into scenes.
// Needs only Node.js and git. Each pack is pinned to a commit or a revision, and keeps its own license.

import { cp, mkdir, readdir, readFile, writeFile } from 'node:fs/promises';
import { basename, dirname, join, posix } from 'node:path';
import { fileURLToPath } from 'node:url';
import { addGodotMaterials, downloadAll, listFiles } from './pack_tools.mjs';

const showroom = join(dirname(dirname(fileURLToPath(import.meta.url))), 'showroom');

// SuperTuxKart keeps its models in Subversion, where a revision never changes
const kartRevision = '18627';
const kartRoot = `https://svn.code.sf.net/p/supertuxkart/code/!svn/bc/${kartRevision}/stk-assets`;
const kartTracks = ['zengarden', 'candela_city'];
const karts = ['tux', 'gnu', 'sara_the_racer', 'kiki', 'nolok'];
const kartMusic = ['garden.ogg', 'theGreatFair.ogg', 'licenses.txt'];
const kartSounds = ['engine_small.ogg', 'skid.ogg', 'nitro.ogg', 'grab_collectable.ogg', 'horn.ogg', 'fireworks_show.ogg', 'river_loop.ogg', 'licenses.txt'];

async function collectKarts(folder) {
  const queue = [];
  const seen = new Set();
  const add = file => {
    if (!seen.has(file)) {
      seen.add(file);
      queue.push(file);
    }
  };
  const get = async file => {
    for (let attempt = 1; ; attempt++) {
      const response = await fetch(`${kartRoot}/${file.split('/').map(encodeURIComponent).join('/')}`).catch(error => ({ ok: false, status: error.message }));
      if (response.ok) {
        return Buffer.from(await response.arrayBuffer());
      }

      if (response.status === 404 || attempt === 3) {
        throw new Error(`${file} gives the status ${response.status}`);
      }
    }
  };
  const list = async path => [...(await get(`${path}/`)).toString().matchAll(/href="([^"?]+)"/g)].map(match => decodeURIComponent(match[1])).filter(name => !name.endsWith('/'));
  const shared = new Set(await list('textures'));
  const addFolder = async path => {
    for (const name of await list(path)) {
      // leaves out what only the menus and the computer drivers read
      if (!/(^screenshot|navmesh|^minimap|_icon\.|\.music$|^sshot)/.test(name)) {
        add(`${path}/${name}`);
      }
    }
  };
  const folders = new Set();
  const addLibrary = async text => {
    const names = [...new Set([...text.matchAll(/<library name="([^"]+)"/g)].map(match => match[1]))].filter(name => !folders.has(name));
    names.forEach(name => folders.add(name));
    await Promise.all(names.map(name => addFolder(`library/${name}`)));
  };

  add('textures/materials.xml');
  add('licenses.txt');
  kartMusic.forEach(name => add(`music/${name}`));
  kartSounds.forEach(name => add(`sfx/${name}`));
  await Promise.all([...kartTracks.map(name => addFolder(`tracks/${name}`)), ...karts.map(name => addFolder(`karts/${name}`))]);
  for (const track of kartTracks) {
    await addLibrary((await get(`tracks/${track}/scene.xml`)).toString());
  }

  // finds the images that a surface needs besides its first one, such as the shape of a leaf
  const others = new Map([...(await get('textures/materials.xml')).toString().matchAll(/<material\s([^>]+)>/g)].map(([, text]) =>
    [text.match(/name="([^"]+)"/)?.[1], [...text.matchAll(/\b(?:mask|normal-map)="([^"]+)"/g)].map(match => match[1])]));
  const addOthers = text => [...text.matchAll(/\b(?:mask|normal-map)="([^"]+)"/g)].map(match => match[1]).filter(name => shared.has(name)).forEach(name => add(`textures/${name}`));

  while (queue.length > 0) {
    await Promise.all(Array.from({ length: 12 }, async () => {
      for (let file = queue.shift(); file; file = queue.shift()) {
        const data = await get(file);
        await mkdir(dirname(join(folder, file)), { recursive: true });
        await writeFile(join(folder, file), data);
        if (file.endsWith('.spm')) {
          for (const name of readKartTextures(data).filter(name => shared.has(name))) {
            add(`textures/${name}`);
            (others.get(name) ?? []).filter(other => shared.has(other)).forEach(other => add(`textures/${other}`));
          }
        } else if (/^(tracks|library|karts)\/.*\/materials\.xml$/.test(file)) {
          addOthers(data.toString());
        } else if (file.endsWith('node.xml')) {
          await addLibrary(data.toString());
        }
      }
    }));
  }
}

// reads the names of the images at the start of a model of SuperTuxKart
function readKartTextures(data) {
  const names = [];
  let place = 30;
  for (let count = data.readUInt16LE(28) * 2; count > 0; count--) {
    const size = data[place];
    names.push(data.toString('utf8', place + 1, place + 1 + size));
    place += 1 + size;
  }

  return names.filter(name => name);
}

const shooterModels = ['player/model/player.glb', 'enemies/red_robot/model/red_robot.glb', 'level/forklift/flying_forklift.glb',
  ...['core', 'props', 'structure', 'lights'].map(name => `level/geometry/models/${name}.glb`)];

// puts the models in one folder, next to the images that their materials name
async function gatherShooter(clone) {
  for (const file of shooterModels) {
    await cp(join(clone, file), join(clone, 'models', basename(file)));
  }

  await addGodotMaterials(clone, join(clone, 'models'));
}

const ancientRoot = 'binaries/data/mods/public';
const ancientActors = [
  ...['temple_mars', 'capitoline', 'triumphal_arch', 'civic_centre', 'market', 'barracks', 'house', 'amphitheater_pompeii', 'sp_pantheon', 'temple_vesta',
    'storehouse', 'blacksmith', 'cult_statue', 'wall_long', 'wall_tower', 'wall_gate', 'siege_wall_tower', 'scout_tower'].map(name => `structures/romans/${name}`),
  ...['infantry_swordsman_a', 'infantry_swordsman_e', 'infantry_spearman_e', 'infantry_gladiator_swordsman', 'hero_infantry_swordsman_maximus', 'female_citizen',
    'citizen_male', 'citizen_female', 'healer', 'trader', 'siege_ballista'].map(name => `units/romans/${name}`),
  ...['horse', 'sheep1', 'goat', 'chicken', 'mastiff', 'lion', 'elephant_african_bush', 'peacock'].map(name => `fauna/${name}`),
  ...['mediterranean_cypress', 'mediterranean_cypress_tall', 'cypress_mediterranean_wild', 'olive', 'pine_maritime', 'aleppo_pine', 'poplar_lombardy', 'lavender_bush_01']
    .map(name => `flora/trees/${name}`),
  ...['bush_medit_la', 'bush_medit_me_lush', 'bush_medit_sm_lush', 'bush_hedge'].map(name => `props/flora/${name}`),
].map(name => `${name}.xml`);
const ancientGrounds = ['italy/paving_rome', 'italy/paving_pompeii', 'medit_grass_wild_2', 'medit_city_pavement', 'medit_dirt_e'];
const ancientSounds = ['music/Juno_Protect_You', 'music/Roman_Ingenuity', 'music/Mediterranean_Waves', 'ambient/dayscape/day_temperate_gen_01', 'ambient/building/amb_trade_20',
  'actor/human/movement/Footsteps/Footstep_Rock_Walking'].map(name => `${name}.ogg`);

// follows the description of each building and person, down to the images and the moves
async function chooseAncient(clone, files) {
  const there = new Set(files);
  const chosen = new Set(files.filter(name => name.includes('/art/skeletons/') || /LICENSE/i.test(name)));
  const art = path => posix.join(ancientRoot, 'art', path);
  // names the image without its end, because the game takes the one that is there
  const addImage = path => ['.png', '.dds', ''].some(end => {
    const file = art(`textures/${path.replace(/\.(png|dds)$/, '')}${end || path.slice(-4)}`);
    return there.has(file) && chosen.add(file);
  });
  const queue = ancientActors.map(name => art(`actors/${name}`));
  for (const file of queue) {
    if (chosen.has(file) || !there.has(file)) {
      continue;
    }

    chosen.add(file);
    const text = await readFile(join(clone, file), 'utf8');
    for (const [, name] of text.matchAll(/<mesh>([^<]+)<\/mesh>/g)) {
      chosen.add(art(`meshes/${name.trim()}`));
    }

    for (const [, attributes] of text.matchAll(/<texture\s([^>]+)>/g)) {
      const name = attributes.match(/file="([^"]+)"/)?.[1];
      if (name) {
        addImage(`skins/${name}`);
      }
    }

    for (const [, attributes] of text.matchAll(/<animation\s([^>]+)>/g)) {
      const [name, move] = ['name', 'file'].map(key => attributes.match(new RegExp(`\\b${key}="([^"]+)"`))?.[1]);
      if (move && /^(idle|walk|run|attack_melee)$/i.test(name)) {
        chosen.add(art(`animation/${move}`));
      }
    }

    queue.push(...[...text.matchAll(/\bactor="([^"]+)"/g)].map(match => art(`actors/${match[1]}`)));
    // leaves out the ruins and the falls, which bring dozens of moves
    queue.push(...[...text.matchAll(/<variant[^>]*\bfile="([^"]+)"/g)].map(match => match[1]).filter(name => !/death|destruction|formations|gather|attack_(ranged|capture)|carry/.test(name))
      .map(name => art(`variants/${name}`)));
  }

  ancientGrounds.forEach(name => ['', '_norm', '_spec'].forEach(end => addImage(`terrain/types/${name}${end}`)));
  ancientSounds.forEach(name => chosen.add(`${ancientRoot}/audio/${name}`));
  return chosen;
}

const spaceModels = ['ships/coronatrix', 'ships/sinonatrix', 'ships/wave', 'ships/natrix', 'ships/venturestar', 'ships/malabar', 'ships/bowfin', 'ships/deneb', 'ships/varada',
  'ships/molamola', 'ships/pumpkinseed', 'ships/xylophis', 'stations/orbital_station', 'misc/cargo'];
const spaceSounds = ['music/core/space/Void_Dreamer', 'music/core/space/distant_home', 'music/core/near-spacestation/waltz', 'sounds/Station/Large_Station_ambient', 'sounds/Ship/Hyperdrive_Jump',
  'sounds/Ship/Hyperdrive_Charge', 'sounds/Ship/Pulse_Laser', 'sounds/Ship/Missile_launch', 'sounds/Ship/Explosion_1', 'sounds/Ship/Thruster_large'].map(name => `/data/${name}.ogg`);

const voxelWorld = ['tree/poplar', 'tree/fruit', 'tree/pine_green', 'tree/oak_stump', 'tree/willow', 'shrub/temperate', 'module/misc', 'structure/plots'].map(name => `/assets/world/${name}/*.vox`);
const voxelSpots = ['spots/mage_tower', 'spots/witch-hut', 'spots/camp', 'spots/airship-crashsite_0', 'spots/gnome_spring', 'spots/myrmidon-temple', 'spots/temple_small_0', 'natural/arch',
  'natural/bonfire', 'natural/bonsai', 'natural/dock', 'natural/fallen_tree', 'natural/big_mushroom', 'natural/rock-circle', 'natural/skull-large', 'natural/lionrock_0']
  .map(name => `/assets/world/structure/${name}.vox`);
const voxelSounds = ['soundtrack/overworld/serene_meadows', 'soundtrack/overworld/calming_hills', 'soundtrack/town/rest_assured', 'soundtrack/overworld/highland_of_the_hawk', 'ambience/leaves',
  'sfx/ambient/birdcall_01', 'sfx/ambient/owl_1', 'sfx/ambient/fire', 'sfx/abilities/swing_sword', 'sfx/abilities/arrow_shot_1', 'sfx/abilities/fire_shot_1', 'sfx/abilities/heal',
  'sfx/abilities/minotaur_smash_1', 'sfx/abilities/gigas_frost_roar'].map(name => `/assets/voxygen/audio/${name}.ogg`);

// marks the addresses inside a model as the format asks, because some old files forget the sign and no strict reader opens them
async function fixAddresses(clone, content) {
  for (const file of await listFiles(join(content, 'art/meshes'), '.dae')) {
    const text = await readFile(file, 'utf8');
    const fixed = text.replace(/(<accessor\b[^>]*\bsource=")(?!#)/g, '$1#');
    if (fixed !== text) {
      await writeFile(file, fixed);
    }
  }
}

const liblastCommit = '0576acdba3369d607dbdd5752c25563945218108';
const liblastFiles = [
  'LICENSE',
  'src/game/data/game/maps/city.glb',
  'src/game/data/game/characters/bot01.gltf',
  'src/game/data/game/characters/bot01.bin',
  'src/game/data/game/weapons/assault_rifle/assault_rifle.gltf',
  'src/game/data/game/weapons/assault_rifle/assault_rifle.bin',
];

// fetches the few files of Liblast through the Codeberg API, because raw git endpoints time out under load
async function collectLiblast(folder) {
  for (const file of liblastFiles) {
    const response = await fetch(`https://codeberg.org/api/v1/repos/Liblast/Liblast/contents/${file}?ref=${liblastCommit}`);
    if (!response.ok) {
      throw new Error(`${file} gives the status ${response.status}`);
    }

    const body = await response.json();
    const out = join(folder, file.replace(/^src\/game\/data\/game\//, ''));
    await mkdir(dirname(out), { recursive: true });
    await writeFile(out, Buffer.from(body.content, 'base64'));
  }
}

const packs = [
  { name: 'SuperTuxKart', commit: kartRevision, patterns: [...kartTracks, ...karts, ...kartMusic, ...kartSounds], collect: collectKarts },
  {
    // has no dot at the end, because Windows cannot open such a folder
    name: '0 AD',
    url: 'https://gitea.wildfiregames.com/0ad/0ad.git',
    commit: 'bcb64672dc0520791bf94da22ab5670ea84264f6',
    patterns: [...['actors', 'variants', 'skeletons', 'meshes', 'animation', 'textures/skins'].map(name => `/${ancientRoot}/art/${name}/`), `/${ancientRoot}/art/LICENSE.txt`,
      ...['', '_norm', '_spec'].flatMap(end => ancientGrounds.map(name => `/${ancientRoot}/art/textures/terrain/types/${name}${end}.*`)),
      `/${ancientRoot}/audio/LICENSE.txt`, ...ancientSounds.map(name => `/${ancientRoot}/audio/${name}`)],
    root: ancientRoot,
    choose: chooseAncient,
    fix: fixAddresses,
    lfs: 'https://gitea.wildfiregames.com/0ad/0ad/media/commit',
  },
  {
    name: 'Godot shooter',
    url: 'https://github.com/godotengine/tps-demo',
    commit: 'a82f15448e9b015440d3bbdf5e10801b260c4e9f',
    patterns: ['/LICENSE.md', '/player/', '/enemies/', '/level/', '/door/', '!*.blend', '!*.import', '!*.gd', '!*.uid', '!*.res', '!*.exr', '!*.occ'],
    root: '.',
    fix: gatherShooter,
  },
  {
    name: 'GDQuest meadow',
    url: 'https://github.com/gdquest-demos/godot-4-3d-third-person-controller',
    commit: 'b3bd6e81084f568be8aa44a69a0c2b1e52e806b3',
    // leaves out the sounds, because the license only covers the models and the images
    patterns: ['/LICENSE', '/main.tscn', '/player/', '/enemies/', '/level/', '!*.wav', '!*.mp3', '!*.import', '!*.gd', '!*.uid', '!*.res'],
    root: '.',
  },
  {
    name: 'Pioneer',
    url: 'https://github.com/pioneerspacesim/pioneer',
    commit: '5aa96504b9c53cd2d27684506f6bbc3e896ef10c',
    patterns: ['/AUTHORS.txt', '/licenses/CC-BY-SA-3.0.txt', ...spaceModels.map(name => `/data/models/${name}/`), ...spaceSounds, '!*_coll.dae'],
    root: '.',
  },
  {
    name: 'Veloren',
    url: 'https://gitlab.com/veloren/veloren.git',
    commit: 'ec255cd99bd4d96eba0db1d450196ac7d5a8566e',
    patterns: ['/LICENSE', '/assets/credits.ron', ...voxelWorld, ...voxelSpots, ...voxelSounds],
    root: '.',
    lfs: 'https://gitlab.com/veloren/veloren/-/raw',
  },
  {
    // uses a community mirror, because Blender Studio keeps the raw repository behind a subscription
    name: 'Dogwalk',
    url: 'https://github.com/nikitalita/DOGWALK',
    commit: '34c527e59939fd40d315144aabe5127a571d8e71',
    patterns: [
      '/LISCENCE.md', '/asset_index.json', '/source/levels/world.tscn',
      '/assets/sets/world/', '/assets/sets/hub/', '/assets/sets/clearing/', '/assets/sets/fence/', '/assets/sets/textures/',
      '/assets/lib/', '/assets/props/', '/assets/char/', '/assets/textures/*.png',
      ...['FOREST', 'POND', 'IDLE_WALK_RUN', 'OUTRO'].map(name => `/assets/music/${name}.ogg`),
      ...['world/LOOP-wind', 'world/LOOP-birds', 'world/LOOP-water', 'chocomel/ACTN-chocomel-bark-0'].map(name => `/assets/sfx/${name}.ogg`),
      ...['LOOP-chocomel-idle', 'LOOP-chocomel-run', 'LOOP-pinda-idle_happy', 'LOOP-pinda-walk'].map(name => `/animations/world/${name}/`),
      // leaves out the logos, which the license excludes, and the unused editor files
      '!/assets/props/logo/', '!/assets/props/emote_bubble/', '!/assets/props/snowman_emotes/',
      '!*.import', '!*.gd', '!*.uid', '!*.tres', '!*.gdshader', '!*.gdshaderinc',
    ],
    root: '.',
  },
  {
    name: 'FlightGear',
    url: 'https://gitlab.com/flightgear/fgdata',
    commit: '7cf0276172b54ae1a3daf7570fdcc770550697e1',
    patterns: [
      '/LICENSE.md',
      '/Models/Geometry/Nimitz/', '/Models/Aircraft/', '/Models/Maritime/Military/',
      ...['jet', 'rotor', 'prop', 'rain', 'exhaust_loop', 'blade_vortex'].map(name => `/Sounds/${name}.wav`),
      '!*.xml',
    ],
    root: '.',
  },
  {
    name: 'Thrive',
    url: 'https://github.com/Revolutionary-Games/Thrive',
    commit: '30161e867840151b90abb8129fb33ac26b6298a8',
    patterns: [
      '/LICENSE.txt', '/assets/LICENSE.txt',
      '/assets/models/**/*.glb',
      ...['microbe-theme-1', 'microbe-theme-3', 'microbe-theme-6', 'multicellular-theme-1',
        'soundeffects/microbe-ambience', 'soundeffects/underwater-explosions-ambience', 'soundeffects/microbe-movement-1', 'soundeffects/reproduction']
        .map(name => `/assets/sounds/${name}.ogg`),
    ],
    root: '.',
    lfsBatch: 'https://dev.revolutionarygamesstudio.com/api/v1/lfs/thrive',
  },
  {
    name: 'Emergence',
    url: 'https://github.com/Leafwing-Studios/Emergence',
    commit: '1dc8ab5050739f8047f24c7a3f60ab091cd46888',
    patterns: [
      '/LICENSE-MIT', '/LICENSE-APACHE', '/emergence_game/assets/CREDITS.md', '/emergence_game/assets/LICENSE-NON-FONT',
      '/emergence_game/assets/**/*.gltf', '/emergence_game/assets/**/*.png',
    ],
    root: 'emergence_game/assets',
    lfs: 'https://media.githubusercontent.com/media/Leafwing-Studios/Emergence',
  },
  {
    name: 'Godot truck town',
    url: 'https://github.com/godotengine/godot-demo-projects',
    commit: '64e8cd6dd1495acf1dfa1461d632b9b18abeab0e',
    patterns: ['/LICENSE.md', '/3d/truck_town/', '!*.import', '!*.gd', '!*.uid', '!*.blend'],
    root: '3d/truck_town',
  },
  {
    name: 'Speed Dreams',
    url: 'https://forge.a-lec.org/speed-dreams/speed-dreams-data',
    commit: 'ca89759acffc34ed457a587e94bd85ec17e25772',
    patterns: [
      '/LICENSE',
      '/data/tracks/circuit/jarama/*.png', '/data/tracks/circuit/jarama/jarama-src.ac', '/data/tracks/circuit/jarama/jarama.xml',
      '/data/cars/models/sc-cavallo-360/*.png', '/data/cars/models/sc-cavallo-360/sc-cavallo-360-src.ac', '/data/cars/models/sc-cavallo-360/driver-src.ac',
      '/data/cars/models/sc-cavallo-360/360.wav',
      ...['BuildingNestsintheRuins', 'Control', 'SoDoesHope', 'qualifications'].map(name => `/data/data/music/${name}.ogg`),
      '/data/data/music/readme.txt',
      ...['v10_raw', 'skid_tyres', 'gear_change1'].map(name => `/data/data/sound/${name}.wav`),
    ],
    root: '.',
  },
  {
    name: 'Liblast',
    commit: liblastCommit,
    patterns: liblastFiles,
    collect: collectLiblast,
  },
  {
    name: 'Warzone 2100',
    url: 'https://github.com/Warzone2100/warzone2100',
    commit: '86d36a711877da1443c7d81bd420a05b88dc9c3a',
    patterns: [
      '/COPYING', '/AUTHORS',
      '/data/base/structs/*.pie', '/data/base/components/bodies/*.pie', '/data/base/components/weapons/*.pie',
      '/data/base/components/prop/*.pie', '/data/base/features/*.pie',
      ...['building/oilpump', 'building/powerhum', 'building/ecmtower', 'explons/atnkexpl', 'explons/lrgexpl', 'vehicle/hovmove', 'vehicle/cyber-move']
        .map(name => `/data/base/audio/sfx/${name}.ogg`),
    ],
    root: '.',
    extras: [{
      url: 'https://github.com/Warzone2100/data-texpages',
      commit: 'd9a6466f234a4eb22f7bff541673e1d296c78167',
      patterns: ['/*.png'],
      to: 'data/base/texpages',
    }],
  },
  {
    name: 'MegaGlest',
    url: 'https://github.com/MegaGlest/megaglest-data',
    commit: 'f5ab4c1dedcc4568f784ed5ebbcec96290fd4456',
    patterns: [
      '/docs/cc-by-sa-3.0-unported.txt', '/docs/AUTHORS.data.txt',
      '/techs/megapack/factions/magic/',
      '/tilesets/dark_forest/',
      '/data/core/menu/music/menu_music.ogg',
      '!*.xml', '!*.bmp',
    ],
    root: '.',
  },
  {
    name: 'Neverball',
    url: 'https://github.com/Neverball/neverball',
    commit: '284c53808bd5fc29bc31f4adc6a55583f58d693f',
    patterns: [
      '/LICENSE.md',
      '/data/map-easy/easy.map', '/data/map-easy/corners.map', '/data/map-easy/curved.map', '/data/map-easy/lollipop.map',
      '/data/textures/mtrl/', '/data/ball/basic-ball/', '/data/ball/saturn/', '/data/ball/ufo/',
      '/data/bgm/track1.ogg', '/data/bgm/track2.ogg', '/data/bgm/track3.ogg', '/data/bgm/title.ogg',
      '/data/snd/coin.ogg', '/data/snd/goal.ogg', '/data/snd/jump.ogg',
    ],
    root: 'data',
  },
  {
    name: 'LibreQuake',
    url: 'https://github.com/MissLav/LibreQuake',
    commit: '53d20d5b358d781cee98ab71ec1c1695ef8261ad',
    patterns: [
      '/docs/librequake-docs/copying',
      '/lq1/maps/src/e1/lq_e1m1.map', '/lq1/maps/src/dm/lqdm1.map',
      '/lq1/progs/armor.mdl', '/lq1/progs/candle.mdl', '/lq1/progs/demon.mdl', '/lq1/progs/flame.mdl', '/lq1/progs/enforcer.mdl',
      '/lq1/music/track02.ogg', '/lq1/music/track04.ogg', '/lq1/music/track07.ogg',
      '/texture-wads/', '!*.xcf', '!*.psd', '!*.ora', '!*.wad',
    ],
    root: '.',
  },
  {
    name: 'Xonotic',
    url: 'https://github.com/xonotic/xonotic-maps.pk3dir',
    commit: 'bc14e04e91b613efce41e38e7788cbf52aad3861',
    patterns: [
      '/maps/atelier.map', '/maps/atelier.license.txt', '/maps/solarium.map',
      '/textures/map_atelier/', '/textures/map_solarium/', '/textures/common/', '/textures/exx/', '/textures/exomorphx/',
      '/textures/phillipk2x/', '/textures/trak5x/', '/textures/trak6x/', '/textures/trak7x/', '/textures/liquids_water/', '/textures/skies/',
      '/models/containers/', '/models/crystals/',
      '!*.xcf', '!*_norm.*', '!*_gloss.*', '!*_bump.*', '!*_glow.*',
    ],
    root: '.',
    extras: [
      {
        url: 'https://github.com/xonotic/xonotic-music.pk3dir',
        commit: '89bd037ad5d7c35fef606f5860d13b8fdbda8e88',
        patterns: ['/sound/cdtracks/rising-of-the-phoenix.ogg', '/sound/cdtracks/northern-lights.ogg', '/sound/cdtracks/neon.ogg', '/sound/cdtracks/inner-peace.ogg'],
        to: '.',
      },
      {
        url: 'https://github.com/xonotic/xonotic-data.pk3dir',
        commit: '71039905714b83467fc01e12fc5e7c4d5b97d1db',
        patterns: ['/models/player/erebus.iqm', '/models/player/nyx.iqm', '/models/player/pyria.iqm', '/textures/erebus.tga', '/textures/nyx.tga', '/textures/pyria.tga', '/textures/pyriahair.tga'],
        to: '.',
      },
    ],
  },
];

// gets one pack when its name is given, to try a change without the others
const [only] = process.argv.slice(2);
if (await downloadAll(only ? packs.filter(pack => pack.name === only) : packs, showroom)) {
  const folders = await readdir(showroom);
  console.log(`\nThe showroom has ${folders.length} packs in ${showroom}\nStart it: dotnet run --project src/Showroom`);
}
