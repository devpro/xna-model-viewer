#!/usr/bin/env node
// Downloads parts of open source games into the showroom folder, which the showroom turns into scenes.
// Needs only Node.js and git, and Blender for the packs that only it can read. Each pack is pinned to a commit, a revision or a SHA256, and keeps its own license.

import { execFile } from 'node:child_process';
import { cp, mkdir, readdir, readFile, rename, rm, writeFile } from 'node:fs/promises';
import { basename, dirname, join, posix, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { promisify } from 'node:util';
import { addGodotMaterials, downloadAll, downloadZip, downloadZippedModel, fetchVerified, listFiles } from './pack_tools.mjs';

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
  ...['wonder', 'library', 'lighthouse', 'civic_centre', 'temple', 'temple_2', 'market', 'house', 'fortress', 'barracks', 'dock', 'kiosk', 'farmstead', 'storehouse', 'blacksmith', 'statue_isis',
    'stall_big', 'stall_med', 'stall_small_a', 'stall_small_b', 'merchant_ship', 'fishing_boat', 'quinquereme', 'trireme'].map(name => `structures/ptolemies/${name}`),
  ...['pyramid_large', 'pyramid_small', 'temple_amun', 'shrine', 'house', 'wonder', 'merchant_sail'].map(name => `structures/kushites/${name}`),
  ...['citizen_female', 'citizen_male', 'female_citizen', 'healer', 'fisherman', 'infantry_pikeman_e', 'infantry_swordsman_e', 'hero_infantry_archer_cleopatra', 'camel_archer_b_m', 'camel_archer_b_r']
    .map(name => `units/ptolemies/${name}`),
  ...['citizen_female', 'citizen_male', 'healer', 'trader', 'infantry_archer_e', 'infantry_spearman_e'].map(name => `units/kushites/${name}`),
  ...['camel', 'crocodile', 'hippopotamus', 'donkey', 'cow', 'sanga_cattle', 'gazelle', 'giraffe_adult'].map(name => `fauna/${name}`),
  ...['palm_date_new', 'palm_date_new_2', 'palm_date_new_3', 'palm_date_new_4', 'palm_date_new_fruit', 'palm_doum', 'palm_senegal_date', 'acacia', 'tamarix', 'fig'].map(name => `flora/trees/${name}`),
  ...['papyrus', 'cattails', 'reeds_giant', 'reeds_pond_lush_a', 'water_lillies', 'bush_desert_a', 'bush_desert_dry_a', 'plant_desert_a', 'grass_field_lush_tall'].map(name => `props/flora/${name}`),
  ...['kushites/statue_ram', 'kushites/statue_lion', 'han/temple_lantern', 'han/temple_cauldron'].map(name => `props/structures/${name}`),
  ...['wonder', 'imperial_court', 'imperial_ministry', 'pagoda', 'temple', 'shrine', 'civil_centre', 'academy', 'market', 'house', 'barracks', 'forge', 'storehouse', 'farmstead',
    'dock', 'tower_great', 'wall_long', 'wall_gate', 'wall_tower', 'misc_bixie', 'merchant_ship', 'fishing_ship', 'towership', 'corral'].map(name => `structures/han/${name}`),
  ...['citizen_female', 'citizen_male', 'female_citizen', 'healer', 'minister', 'trader', 'infantry_halberdman_e', 'infantry_crossbowman_e', 'infantry_swordsman_e',
    'hero_infantry_liu_bang'].map(name => `units/han/${name}`),
  ...['tiger', 'deer', 'pig1', 'piglet', 'rabbit1', 'horse_bay_01'].map(name => `fauna/${name}`),
  ...['bamboo', 'bamboo_02', 'bamboo_single', 'cherryblossom', 'cherry_small', 'maple_autumn', 'willow_a', 'pine', 'pine_black', 'oak_hungarian'].map(name => `flora/trees/${name}`),
  ...['pond_lillies_large', 'ferns', 'bush_tempe_me_lush', 'bush_tempe_sm_lush', 'flower_bright', 'reeds_pond_lush_b', 'grass_field_flowering_tall'].map(name => `props/flora/${name}`),
  ...['apadana', 'palace', 'hall', 'tachara', 'babylonian_tower', 'gardens_struct', 'temple', 'shrine', 'civil_centre', 'fortress', 'market', 'house', 'ice_house', 'barracks', 'blacksmith', 'stable',
    'farmstead', 'storehouse', 'lamassu', 'lamassu_plinth', 'lamassu_small', 'wall_gate', 'wall_long', 'wall_tower'].map(name => `structures/achaemenids/${name}`),
  ...['citizen_female', 'citizen_male', 'female_citizen', 'healer', 'trader', 'infantry_spearman_e', 'infantry_archer_e', 'infantry_spearman_c2', 'hero_infantry_archer_xerxes',
    'cavalry_spearman_e_m', 'cavalry_spearman_e_r'].map(name => `units/achaemenids/${name}`),
  ...['bush_tempe_la_lush', 'grass_soft_dry_large_tall', 'grass_soft_dry_small_tall', 'grass_field_dry_tall'].map(name => `props/flora/${name}`),
  ...['stone_desert_boulder', 'stone_desert_med'].map(name => `geology/${name}`),
  ...['obelisk', 'obelisk_b', 'statues_ptol', 'amphorae', 'block_sandstone', 'blocks_sandstone_pile_a', 'produce_bins', 'well_1_c'].map(name => `props/special/eyecandy/${name}`),
  ...['big_stupa', 'palace', 'temple', 'civil_centre', 'fortress', 'house', 'market', 'barracks', 'blacksmith', 'stable_elephant', 'farmstead', 'storehouse', 'dock', 'misc_structure_01',
    'wall_gate', 'wall_long', 'wall_tower', 'tower_double', 'merchant_ship', 'fishing_ship'].map(name => `structures/mauryas/${name}`),
  ...['citizen_female', 'citizen_male', 'female_citizen', 'healer', 'trader', 'infantry_archer_e', 'infantry_spearman_e', 'infantry_swordsman_e', 'infantry_maceman_c',
    'hero_infantry_archer_ashoka', 'support_elephant', 'elephantry_archer_e_m'].map(name => `units/mauryas/${name}`),
  ...['temple', 'erechtheion', 'propylaea', 'temple_athena_nike', 'cult_statue_athena', 'prytaneion', 'stoa_painted', 'theater', 'gymnasium', 'civil_centre', 'fortress', 'barracks', 'dock', 'trireme',
    'fishing_boat', 'wall_long', 'wall_tower'].map(name => `structures/athenians/${name}`),
  ...['house', 'market', 'blacksmith', 'storehouse', 'farmstead', 'temple_epic', 'shrine_01', 'shrine_02', 'cult_statue_poseidon', 'cult_statue_discobolus', 'merchant'].map(name => `structures/hellenes/${name}`),
  ...['macedonians/library', 'spartans/stoa', 'seleucids/wonder', 'macedonians/wonder'].map(name => `structures/${name}`),
  ...['citizen_female', 'citizen_male', 'female_citizen', 'healer', 'trader', 'infantry_spearman_e', 'infantry_swordsman_c', 'hero_healer_hippocrates', 'hero_infantry_spearman_pericles']
    .map(name => `units/athenians/${name}`),
  ...['wonder', 'super_dock', 'temple_big', 'temple', 'palace', 'government_centre', 'civil_centre', 'apartment', 'house', 'market', 'market_old', 'cenotaph', 'tophet', 'barracks', 'fortress', 'dock',
    'embassy_celtic', 'embassy_iberian', 'embassy_italic', 'stable_elephant', 'blacksmith', 'storehouse', 'farmstead', 'wall_gate', 'wall_long', 'wall_tower', 'merchant_ship', 'quinquereme', 'trireme',
    'bireme'].map(name => `structures/carthaginians/${name}`),
  ...['citizen_female', 'citizen_male', 'female_citizen', 'healer', 'trader', 'infantry_spearman_e', 'infantry_archer_e', 'hero_infantry_swordsman_hannibal', 'elephantry_c_m'].map(name => `units/carthaginians/${name}`),
  ...['uffington_horse', 'crannog', 'civic_centre', 'house', 'temple', 'wonder', 'barracks', 'blacksmith', 'farmstead', 'storehouse', 'market', 'kennel', 'plot_corral', 'scout_tower', 'fortress', 'special',
    'wall_gate', 'wall_long', 'wall_tower'].map(name => `structures/britons/${name}`),
  ...['civic_centre', 'house', 'wonder', 'cult_statue', 'market', 'temple', 'theater', 'storehouse', 'farmstead', 'blacksmith'].map(name => `structures/gauls/${name}`),
  ...['homestead', 'house', 'hut', 'longhouse', 'tavern', 'temple', 'stone_monument', 'small_stone_monument', 'rowboat', 'skiff', 'fishing_boat', 'dock', 'special'].map(name => `structures/celts/${name}`),
  ...['great_hall', 'house', 'wagon', 'cult_statue'].map(name => `structures/germans/${name}`),
  ...['citizen_female', 'citizen_male', 'infantry_spearman_e', 'infantry_swordsman_c', 'hero_infantry_swordsman_boudicca', 'wolfhound'].map(name => `units/britons/${name}`),
  ...['infantry_swordsman_e', 'infantry_spearman_e', 'infantry_carnyx_c', 'hero_infantry_swordsman_vercingetorix'].map(name => `units/gauls/${name}`),
  ...['elephant_asian', 'elephant', 'zebu', 'horse_white', 'horse_celtic', 'pony', 'wolf', 'fox_red', 'crow', 'crow_circle', 'seagull', 'seagull_circle', 'hawk', 'sheep2', 'sheep3', 'boar', 'deer1', 'deer2', 'rooster']
    .map(name => `fauna/${name}`),
  ...['banyan', 'teak', 'banana', 'palm_areca', 'palm_tropical', 'palm_tropical_tall', 'palm_palmyra', 'mangrove', 'strangler', 'carob', 'cypress_mediterranean_windswept', 'palm_cretan_date',
    'palm_medit_fan_palm', 'pine_maritime_short', 'cedar_atlas', 'oak_new', 'oak_large', 'oak_old', 'oak_holly', 'european_beech', 'euro_birch_tree', 'elm', 'apple', 'apple_bloom', 'fir_tree',
    'orchard_tree', 'pine_w'].map(name => `flora/trees/${name}`),
  ...['bush_tropic_a', 'bush_tropic_b', 'plant_tropic_a', 'plant_tropic_large', 'shrub_fanpalm', 'shrub_tropic_palm', 'shrub_tropic_plant_a', 'shrub_tropic_plant_b', 'shrub_tropic_plant_flower',
    'grass_tropic_field_tall', 'grass_tropical', 'bush_medit_underbrush', 'bush_medit_la_lush', 'grass_medit_flowering_tall', 'cypress_potted_a', 'bush_highlands', 'grass_soft_large_tall',
    'grass_soft_small_tall', 'grass_field_bloom_short', 'temperate_forest_floor_grass', 'foliagebush', 'plant_medit_artichoke'].map(name => `props/flora/${name}`),
  ...['stone_granite_boulder', 'stone_granite_large', 'stone_granite_med', 'stone_granite_greek_boulder', 'stone_granite_greek_large', 'stone_granite_greek_med', 'highland1_moss', 'highland2_moss']
    .map(name => `geology/${name}`),
  ...['standing_stones', 'campfire', 'hay_cart', 'hay_large', 'handcart_1', 'barrel_a', 'basket_celt_a', 'statue_aphrodite_huge', 'statue_aphrodite_small', 'statue_discobolus', 'statue_poseidon',
    'column_doric', 'column_doric_fallen', 'vase_hele_a', 'crate_pile', 'crate_a', 'box_pile', 'awning_wood_large', 'awning_wood_small', 'unyoked_chariot_celt', 'woodcord', 'well_1_a', 'table1_long',
    'fence_stone_medit', 'greek_temple_unfinished'].map(name => `props/special/eyecandy/${name}`),
].map(name => `${name}.xml`);
const ancientGrounds = ['italy/paving_rome', 'italy/paving_pompeii', 'medit_grass_wild_2', 'medit_city_pavement', 'medit_dirt_e', 'sahara/sand_02', 'sahara/farmland_01',
  'desert_city_tile_plaza', 'temperate/grass_02', 'temperate/paving_002', 'temperate/paving_003',
  'desert_dirt_persia_1', 'desert_city_tile_pers', 'sahara/paving_stones_01', 'aegean_anatolia/paving_02',
  'india/grass_02', 'india/forestfloor_001', 'india/paving_01', 'india/dirt_01', 'aegean_anatolia/rocks_plants_01', 'aegean_anatolia/paving_01', 'aegean_anatolia/paving_03', 'medit_cliff_greek',
  'medit_sand', 'temperate/grass_04', 'temperate/grass_dirt_01', 'temperate/forestfloor_003', 'temperate/mud_01'];
const ancientSounds = ['music/Eastern_Dreams', 'music/Sunrise', 'music/Land_Between_Rivers', 'music/Cradle_of_Civilization', 'music/Sands_of_Time',
  'music/Along_the_Nile', 'music/Valley_of_the_Nile', 'music/Ammon-Ra', 'ambient/building/amb_port_20', 'ambient/dayscape/day_tropical_10', 'music/Juno_Protect_You', 'music/Roman_Ingenuity', 'music/Mediterranean_Waves', 'ambient/dayscape/day_temperate_gen_01', 'ambient/building/amb_trade_20',
  'music/Beyond_The_Indus', 'music/Karmic_Confluence', 'music/In_the_Shadow_of_Olympus', 'music/Elysian_Fields', 'music/The_Hellespont', 'music/Peaks_of_Atlas', 'music/Land_between_the_two_Seas',
  'music/Mirage', 'music/Highland_Mist', 'music/Celtica', 'music/Tavern_in_the_Mist', 'ambient/dayscape/day_temperate_gen_02',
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

const cafeNames = text => Object.fromEntries([...text.matchAll(/^\[ext_resource type="Material".*path="([^"]+)" id="([^"]+)"/gm)].map(match => [match[2], basename(match[1], '.tres')]));

// gives the models of the street their materials, which only the scenes of Godot name
async function gatherCafe(clone, content) {
  await mkdir(content, { recursive: true });
  const models = await listFiles(join(clone, 'Meshes'), '.glb');
  for (const file of models) {
    const name = relative(join(clone, 'Meshes'), file).slice(0, -'.glb'.length);
    const scene = await readFile(join(clone, 'Scenes', `${name}.tscn`), 'utf8');
    const names = cafeNames(scene);
    const chosen = new Map();
    for (const block of scene.split(/^(?=\[)/m)) {
      const node = block.match(/^\[node name="([^"]+)"/)?.[1];
      const material = names[block.match(/^surface_material_override\/0 = ExtResource\("([^"]+)"\)/m)?.[1]];
      if (node && material) {
        chosen.set(node, material);
      }
    }

    const data = await readFile(file);
    const end = 20 + data.readUInt32LE(12);
    const model = JSON.parse(data.toString('utf8', 20, end));
    model.materials = [...new Set(chosen.values())].map(material => ({ name: material }));
    for (const node of model.nodes.filter(node => node.mesh !== undefined)) {
      // writes the name as Godot does, which refuses these signs
      const material = model.materials.findIndex(entry => entry.name === chosen.get(node.name.replace(/[.:@/"%]/g, '_')));
      if (material < 0) {
        // leaves out what has no material, because it only blocks the light in the game
        delete node.mesh;
        continue;
      }

      model.meshes[node.mesh].primitives.forEach(primitive => primitive.material = material);
    }

    const text = Buffer.from(JSON.stringify(model));
    const json = Buffer.concat([text, Buffer.alloc(-text.length & 3, ' ')]);
    const head = Buffer.from(data.subarray(0, 20));
    head.writeUInt32LE(20 + json.length + data.length - end, 8);
    head.writeUInt32LE(json.length, 12);
    await writeFile(join(content, basename(file)), Buffer.concat([head, json, data.subarray(end)]));
  }

  await addGodotMaterials(clone, content);
  for (const name of ['LICENSE-ASSETS', 'ATTRIBUTION', 'MainScene.tscn', 'Meshes/Bent_Quad.obj', 'Textures/Miscellaneous/MASTER_Room_Interior_BaseColor.dds', ...cafeSounds]) {
    await cp(join(clone, name), join(content, basename(name)));
  }
}

const cafeSounds = ['daymusic', 'nightmusic', 'night_bg'].map(name => `Audio/${name}.ogg`);

// takes the parts for glTF of the archives of Intel, which hold every model again for four other programs
const palaceParts = {
  830833: '8baa96bd56237c35a5bf98431bd5a1b975340ee1c726c416cd190dc097a445de',
  726650: '1d4ad073029fdb2a037e1d1fd1020e164900d965a3b9e96c49ca953aa71d555d',
  726656: '898250821c05904a60cb1f11e62ede87a98b3c5c56338aae9d21b823d837e296',
  726662: '3d0ab397119505f365bf8b00abeb04caae77d16e6e785e127755c15224fb05c1',
  726676: '569bb62fe8186b1994b49de17573583bffedc7bc6951c63ccf5910ec0d683974',
};

async function collectPalace(folder) {
  // goes on after a part that fails, so that the message names all of them
  const results = await Promise.allSettled(Object.entries(palaceParts).map(([id, hash]) => downloadZippedModel(`https://cdrdv2.intel.com/v1/dl/getContent/${id}`, hash, folder)));
  const errors = results.filter(result => result.status === 'rejected').map(result => result.reason.message);
  if (errors.length > 0) {
    throw new Error(errors.join('\n'));
  }
}

// takes the scenes of Benedikt Bitterli in the format of PBRT, without his pictures of them
const rooms = {
  kitchen: '8506052f2b938ef6c873941f2eb29f666c9678463ba153458da6b14a21b796b0',
  staircase: '55ea2f43718fe58c22cf92b4f3a84f28027bcd2797ecc47ba4c2f1a18b288f9f',
  staircase2: '102224b8e8210b68f9e4659fe954f7db5d826484b4bb475d89a6fded00f72a72',
  'living-room': '40d44611eaf43c2906f00f72233ad9db15bcd02f581761d2baf8706289e960c4',
  'living-room-2': '9e995f49fd1f9d9e0496520a7e032f8f50c92dfd9da26080f72d2306f1da370d',
  'living-room-3': '87d3a13060954e1bd79cbb3e1b6677c84ae8843832121296352d4766f75a29bf',
  bedroom: '2196013ad4009f0fe6e432486a2d76ad3b8837c005ead5d958398960c8b3cdcd',
  bathroom: '44cbfe883a0db857b93434b512ecff84caf793fb775828c25d7c88b2eae149ad',
  bathroom2: '7aec71e80fe98f59c96fafb02dad4e7a33ef1b15016f03704cf777c7c19ffb60',
  'dining-room': '55f9b09caee9bf0eda25bda86b71a90a732d80ac6a0b7e3825456d9baeab2cdd',
  classroom: 'c921202e1a03106d620ad96508609b03a2ad2c69b40c7ea867de6430bdb5969a',
  spaceship: '068c8ba17bd956723fa6fedc6ddcb9020c59367ab1749e4089371520e9ebe5fc',
  car: 'e969f20c52e8923f66e9b9dfbd8bea0b22289166ac4e916d23cf7f49bdeeb528',
  car2: '767e56592fffd7a835058d5f38808d534d07a2b01976e7a5ec0053be18b1b32c',
};

async function collectRooms(folder) {
  // gets one archive after the other, because the server is the one of a single person
  for (const [name, hash] of Object.entries(rooms)) {
    await downloadZip(`https://benedikt-bitterli.me/resources/pbrt-v4/${name}.zip`, hash, folder, file => !file.includes('TungstenRender'));
  }
}

// names the trees of the pavilion, which are in the folder of another scene
const pavilionTrees = [
  ...[64, 65, 66, 67, 68, 69, 70, 71, 72, 78, 79, 80, 81, 82].map(number => `/landscape/geometry/mesh_${String(number).padStart(5, '0')}.ply`),
  '/landscape/textures/Betula_pendula_*.png', '/landscape/textures/Tilia_tomentosa_*.png',
];

const zeroDayHash = 'a9d040fe9720ee88937778659205fd76bad4499431a37156aaeeba382f08d592';

// leaves out the seventh measure with white lights only, because the one with colors holds the same machines
const collectZeroDay = folder => downloadZip('https://developer.nvidia.com/downloads/beeple', zeroDayHash, folder, name => name !== 'MEASURE_SEVEN/MEASURE_SEVEN.fbx');

const templeHash = '672b2ee05f5c7f3b51b56602d7ffe1cb2ce17a7df4038109dda942872aec16ac';

// leaves out the images of the sky, because the showroom draws its own
const collectTemple = folder => downloadZip('https://developer.nvidia.com/downloads/sun-temple', templeHash, folder, name => !name.endsWith('.hdr'));

const courtyardHash = '85874077735808150e679b3c71d70a37a270cb8833f4911325aa1099da3f7d4a';

// leaves out the light version of the model
const collectCourtyard = folder => downloadZip('https://casual-effects.com/g3d/data10/research/model/San_Miguel/San_Miguel.zip', courtyardHash, folder, name => !name.includes('low-poly'));

const cathedralHash = 'b7980306d30d4cc93deb3596082cfa63831b3902e51892e386f5e3721ed06e5c';

const collectCathedral = folder => downloadZip('https://casual-effects.com/g3d/data10/research/model/sibenik/sibenik.zip', cathedralHash, folder, () => true);

// refuses the scripts of a file, and the settings of the user
const runBlender = (program, ...options) =>
  promisify(execFile)(program, ['--background', '--factory-startup', '--disable-autoexec', '--python-exit-code', '1', ...options], { maxBuffer: 1 << 26 });

// looks where the installers put it, because the one of Windows does not add it to the PATH
async function findBlender() {
  const windows = join(process.env.ProgramFiles ?? '', 'Blender Foundation');
  const versions = await readdir(windows).catch(() => []);
  const newest = versions.sort((a, b) => b.localeCompare(a, 'en', { numeric: true })).map(name => join(windows, name, 'blender.exe'));
  // ends with the only name that the Microsoft Store gives, which shows no text: the exit code has to tell the version
  for (const program of [process.env.BLENDER, 'blender', ...newest, '/Applications/Blender.app/Contents/MacOS/Blender', 'blender-launcher'].filter(Boolean)) {
    // refuses an older one, which cannot read all that the file holds
    if (await runBlender(program, '--python-expr', 'import bpy; assert bpy.app.version >= (5, 2, 0)').catch(() => null)) {
      return program;
    }
  }

  throw new Error('this pack needs Blender 5.2 or later, from https://www.blender.org/download/. The BLENDER variable can give the path of the program');
}

// names the images that the conversion leaves out, because Blender only uses them in a computation that glTF does not know
const blenderScenes = [
  { name: 'Lone Monk', file: 'cycles/lone-monk_cycles_and_exposure-node_demo.blend', hash: 'eea2bbfb3f9271050f523c8351fca40f2f559ce84b42b0143e949ecdb4594c3b', images: ['LeafSet019_1K_Opacity.jpg'] },
  {
    name: 'Wanderer',
    file: 'eevee/wanderer/wanderer_v2.blend',
    hash: 'fc22fce2cf8a72cabbadf9ee73371aa0e4b63e598a901e670a2b8e0a4302a099',
    images: ['New_Graph_height.png', ...Array.from({ length: 9 }, (_, i) => ['BaseColor', 'Metallic', 'Normal', 'Roughness'].map(kind => `wanderer_${1001 + i}_${kind}.png`)).flat()],
  },
  { name: 'Temple', file: 'eevee/temple/temple.blend', hash: '40ed9d70be5149c54b683aa446810712e0fa11223d09ad3cac5ea29f64d38c54', images: ['GameGrass_Alpha.png', 'Grass_Diffuse.png', 'Grass_Normal.png'] },
  { name: 'Race Spaceship', file: 'eevee/race_spaceship/race_spaceship.blend', hash: '282911120247f944de3a665b2d37f0fcc3254fc3f0c9da38623cdb94eacff71a', images: [] },
  { name: 'Wasp Bot', file: 'eevee/wasp_bot/wasp_bot.blend', hash: 'f2b5fa51681ad90c850ba709657d65a37cc22e2163a04bb902ce1c628fe5082a', images: ['Bump', 'color', 'leather-3.jpg', 'scratched-metal.jpg', 'sss.png'] },
  { name: 'Secret Deer', file: 'splash/blender-3.1-splash.zip', hash: '6d37c25ff01ea3ffb551ff666897b7fcb3d757ee610ed07cd0e295dbac720a7a', images: [], license: 'LICENSE' },
  // leaves out the 180,000 trees of the islands, because they make 350 million triangles
  { name: 'Scanlands', file: 'splash/blender-3.3-splash.blend', hash: '22aa5b6cc69ea9689e40dbeba9fe0aa29536cb682401fb6006573fc628e89cb6', images: [], hasParticles: false },
  { name: 'Red Autumn Forest', file: 'splash/blender-2.91-splash.blend', hash: 'b60bd6d566d202cc9cd8c0bd260a45be0ab8c37fc24e0d2e9c909efa41e94655', images: [] },
  { name: 'Greek Street', file: 'splash/blender-4.0-splash.blend', hash: 'fec31be671d68e2594d087865fb2a8bbbc2929c56e365085a8d4e6af260fb67f', images: [], license: 'LICENSE', paint: 'Attribute' },
  { name: 'Monster Under The Bed', file: 'cycles/monster_under_the_bed_sss_demo_by_metin_seven.blend', hash: '9463082f8d365ad8ae19c1ba86429deb3b532c5a2d0db0b9492c3c759f64d28d', images: [] },
  { name: 'Splash Fox', file: 'splash/blender-2.90-splash.blend', hash: '80b29f6dcd099460a60ae100503188474145495222bd88fea1b4df0bf0383041', images: ['head_color_1', 'head_color_2', 'head_color_3', 'head_color_4', 'paintStrokes_background_v001.png'], license: 'CREDITS: DANIEL', licensePlace: 'text.as_string()', paint: 'Col' },
  // has no license inside, so the page of the demo files gives it
  { name: 'Cozy Kitchen', file: 'splash/blender-3.5-splash.blend', hash: '5f27c41cf828ca15ffd06fc3ad3d971343f6af4a29828c834252229a26dce395', images: [], bakes: true, note: 'Cozy Kitchen, by Nicole Morena, CC-BY-SA: https://www.blender.org/download/demo-files/' },
  { name: 'White Loft', file: 'splash/blender-4.1-splash.blend', hash: '467ce0c73abe2b19764ee0572d7a544565488ca46844002af455fdedb9f4e1fe', images: [], note: 'Splash screen of Blender 4.1, by Lynxsdesign, CC-BY: https://www.blender.org/download/demo-files/' },
  { name: 'Tree Creature', file: 'eevee/tree_creature/tree_creature.blend', hash: 'dfe4dd0c3fc0013087482eb2b158b9b02158adcaadcb4423af044c1facea2e36', images: [1001, 1002, 1003].map(tile => `treeCreature_${tile}_BaseColor.${tile}.png`), license: 'TREE_CREATURE_CREDITS' },
];

// uses the language of Blender for the conversion, because Blender takes its orders in no other way
const convertBlend = ({ images, license = 'README', licensePlace = 'text.name', hasParticles = true, paint, bakes, note }) => [
  'import bpy, os',
  // needs the full path, because the export puts a relative one at the root of the disk
  'os.chdir(os.path.dirname(bpy.data.filepath))',
  ...hasParticles ? [] : ['[item.modifiers.remove(modifier) for item in bpy.data.objects for modifier in list(item.modifiers) if modifier.type == "PARTICLE_SYSTEM"]'],
  // chooses the colors that the artist painted, because the export takes a plain white set when the material mixes its colors
  ...paint ? [`[setattr(mesh.color_attributes, "active_color", colors) for mesh in bpy.data.meshes for colors in [mesh.color_attributes.get("${paint}") or mesh.color_attributes.get("Col")] if colors]`] : [],
  `bpy.ops.export_scene.gltf(filepath=os.path.abspath("scene.gltf"), export_format="GLTF_SEPARATE", export_apply=True, export_animations=False, use_renderable=True${paint || bakes ? ', export_vertex_color="ACTIVE"' : ''})`,
  `[open(name, "wb").write(bpy.data.images[name].packed_file.data) for name in ${JSON.stringify(images)}]`,
  // keeps the license, which the author writes in a text inside the file
  `[open("README.txt", "w", encoding="utf-8").write(text.as_string()) for text in bpy.data.texts if "${license}" in ${licensePlace}.upper()]`,
  ...note ? [`open("README.txt", "w", encoding="utf-8").write("${note}")`] : [],
].join('; ');

const bakeScript = join(import.meta.dirname, 'bake_colors.py');

async function collectBlend(folder, scene) {
  const blender = await findBlender();
  const source = join(folder, 'source.blend');
  await mkdir(folder, { recursive: true });
  const address = `https://download.blender.org/demo/${scene.file}`;
  if (scene.file.endsWith('.zip')) {
    await downloadZip(address, scene.hash, folder, name => name.endsWith('.blend') && !name.includes('__MACOSX'));
    const name = (await readdir(folder, { recursive: true })).find(file => file.endsWith('.blend'));
    await rename(join(folder, name), source);
  } else {
    await writeFile(source, await fetchVerified(address, scene.hash));
  }

  await runBlender(blender, source, ...scene.bakes ? ['--python', bakeScript] : [], '--python-expr', convertBlend(scene));
  await rm(source);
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
    // uses the version of Godot, because the archive of the authors cannot be pinned to a commit
    name: 'Bistro',
    url: 'https://github.com/Jamsers/Bistro-Demo-Tweaked',
    commit: '6844fe7fc07be37b768d5fbc02c0602f2817b259',
    patterns: [
      '/LICENSE-ASSETS', '/ATTRIBUTION', '/MainScene.tscn', '/Scenes/Ground.tscn', '/Scenes/Section*/', '/Materials/', '/Textures/', '/Meshes/Ground.glb', '/Meshes/Section*/*.glb', '/Meshes/Bent_Quad.obj',
      // leaves out the sounds that are not free for every use
      ...cafeSounds.map(name => `/${name}`),
      '!*.import', '!/Textures/Skies/',
    ],
    root: 'bistro',
    fix: gatherCafe,
  },
  {
    name: 'Abandoned Spaceship',
    url: 'https://github.com/perfoon/Abandoned-Spaceship-Godot-Demo',
    commit: '5ddf086848abdcb67414406d148dc81a8b06b15b',
    // leaves out the baked light and the copies of the meshes, which only Godot reads
    patterns: ['/LICENSE', '/README.md', '/Models/**/*.glb', '/Models/**/*.tscn', '/Scenes/**/*.tscn', '/Materials/**/*.png', '/Materials/**/*.jpg', '!/Materials/Effects/', '!*_disp_1k.png'],
    root: '.',
  },
  {
    name: 'AMD Cauldron',
    url: 'https://github.com/GPUOpen-LibrariesAndSDKs/Cauldron-Media',
    commit: 'de9ae2e9787a64e455d60996c35c043e1b8a537d',
    patterns: ['/Brutalism/', '/AbandonedWarehouse/', '/BistroInterior/', '/Campfire/', '/FlipBookAnimationTextures/', '/Wood/'],
    root: '.',
    lfs: 'https://media.githubusercontent.com/media/GPUOpen-LibrariesAndSDKs/Cauldron-Media',
  },
  { name: 'Intel Sponza', patterns: Object.entries(palaceParts).flat(), collect: collectPalace },
  { name: 'Rendering Resources', patterns: Object.entries(rooms).flat(), collect: collectRooms },
  {
    name: 'PBRT Scenes',
    url: 'https://github.com/mmp/pbrt-v4-scenes',
    commit: '30cf4a0346ae5a80a2d7a530a3ef7d0fa4f70572',
    // leaves out the many scenes that only test a renderer
    patterns: ['/README.md', '/barcelona-pavilion/', '/sportscar/', '/bmw-m6/', ...pavilionTrees],
    root: '.',
  },
  { name: 'Zero-Day', patterns: [zeroDayHash], collect: collectZeroDay },
  { name: 'Sun Temple', patterns: [templeHash], collect: collectTemple },
  { name: 'San Miguel', patterns: [courtyardHash], collect: collectCourtyard },
  { name: 'Sibenik', patterns: [cathedralHash], collect: collectCathedral },
  ...blenderScenes.map(scene => ({ name: scene.name, patterns: [scene.hash, convertBlend(scene)], collect: folder => collectBlend(folder, scene) })),
];

// gets one pack when its name is given, to try a change without the others
const [only] = process.argv.slice(2);
if (await downloadAll(only ? packs.filter(pack => pack.name === only) : packs, showroom)) {
  const folders = await readdir(showroom);
  console.log(`\nThe showroom has ${folders.length} packs in ${showroom}\nStart it: dotnet run --project src/Showroom`);
}
