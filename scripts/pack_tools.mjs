// Downloads packs of free models from the repositories of their authors, for the scripts of this folder.
// Needs only Node.js and git: git verifies every file, because each pack is pinned to a commit.

import { execFile } from 'node:child_process';
import { createHash } from 'node:crypto';
import { cp, mkdir, open, readdir, readFile, rename, rm, writeFile } from 'node:fs/promises';
import { basename, dirname, join, posix } from 'node:path';
import { promisify } from 'node:util';
import { crc32, inflateRaw } from 'node:zlib';

const run = promisify(execFile);
const inflate = promisify(inflateRaw);
const parallelDownloads = 4;
const parallelFiles = 8;

export async function listFiles(folder, extension) {
  const entries = await readdir(folder, { recursive: true, withFileTypes: true });
  return entries.filter(entry => entry.isFile() && entry.name.toLowerCase().endsWith(extension)).map(entry => join(entry.parentPath, entry.name));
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
    // cuts leaves and fences out of their image, because Godot numbers its cut modes after the one that mixes colors
    alphaMode: ['OPAQUE', 'BLEND', 'MASK', 'MASK'][number('transparency', 0)] ?? 'BLEND',
    alphaCutoff: [2, 3].includes(number('transparency', 0)) ? number('alpha_scissor_threshold', 0.5) : undefined,
    doubleSided: number('cull_mode', 0) === 2,
  };
}

// gives the models of a Godot game their materials, which the game keeps in files of its own
export async function addGodotMaterials(clone, content) {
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

// changes with the list of files too, so that an edit of this script updates the library
const getVersion = pack => [
  pack.commit, ...(pack.patterns ?? []), JSON.stringify(pack.renames ?? {}), ...(pack.copies ?? []).map(String), ...[pack.fix, pack.choose, pack.collect].filter(step => step).map(String),
].join('\n');

async function isCurrent(pack, library) {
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
  await Promise.all(Array.from({ length: parallelFiles }, async () => {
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

export async function fetchVerified(url, hash) {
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

/**
 * Takes one glTF model out of a large archive on the web, with its images and its license, and leaves the rest there.
 * The SHA256 covers the name and the bytes of every file, because the one of the archive needs all of it.
 */
export async function downloadZippedModel(url, hash, folder) {
  const get = async (from, to) => {
    for (let attempt = 1; ; attempt++) {
      try {
        const response = await fetch(url, { headers: { range: to === undefined ? `bytes=${from}` : `bytes=${from}-${to}` } });
        // refuses the whole archive, which a server without ranges sends
        if (response.status !== 206) {
          await response.body?.cancel();
          throw new Error(`${url} gives the status ${response.status}`);
        }

        return Buffer.from(await response.arrayBuffer());
      } catch (error) {
        if (attempt === 3) {
          throw error;
        }
      }
    }
  };
  const entries = await listZip(get, url);
  const read = name => readZipped(get, entries, name, url);

  const root = [...entries.keys()].find(name => name.endsWith('.gltf'));
  const model = await read(root);
  const { images = [], buffers = [] } = JSON.parse(model);
  const parts = [...images, ...buffers].map(({ uri }) => posix.join(posix.dirname(root), decodeURIComponent(uri)));
  const licenses = [...entries.keys()].filter(name => /license[^/]*\.txt$/i.test(name));
  const names = [...new Set([root, ...parts, ...licenses])].sort();
  const hashes = new Map();
  const queue = [...names];
  await Promise.all(Array.from({ length: parallelFiles }, async () => {
    for (let name = queue.shift(); name; name = queue.shift()) {
      const content = name === root ? model : await read(name);
      hashes.set(name, createHash('sha256').update(content).digest('hex'));
      await writeZipped(folder, name, content);
    }
  }));

  const found = createHash('sha256').update(names.map(name => `${hashes.get(name)}  ${name}\n`).join('')).digest('hex');
  if (found !== hash) {
    throw new Error(`${url} does not have the expected SHA256, but ${found}`);
  }
}

/**
 * Downloads a whole zip archive, verifies its SHA256, and unpacks the files whose name is wanted.
 */
export async function downloadZip(url, hash, folder, isWanted) {
  const data = await fetchVerified(url, hash);
  const get = async (from, to) => data.subarray(from, to === undefined ? undefined : to + 1);
  const entries = await listZip(get, url);
  // skips the folders, whose names end with a slash
  for (const name of [...entries.keys()].filter(name => !name.endsWith('/') && isWanted(name))) {
    await writeZipped(folder, name, await readZipped(get, entries, name, url));
  }
}

async function readZipped(get, entries, name, url) {
  const entry = entries.get(name);
  if (!entry) {
    throw new Error(`${url} does not hold ${name}`);
  }

  // takes a little more than the file, because the header before it has a size that only the header tells
  const data = await get(entry.start, entry.start + 30 + 1024 + entry.packed);
  const start = 30 + data.readUInt16LE(26) + data.readUInt16LE(28);
  const packed = data.subarray(start, start + entry.packed);
  const content = entry.method === 0 ? packed : await inflate(packed);
  if (content.length !== entry.size || crc32(content) !== entry.crc) {
    throw new Error(`${name} is damaged`);
  }

  return content;
}

async function writeZipped(folder, name, content) {
  // stays in the folder, because a name in an archive can have a way up
  if (/^[/\\]|:/.test(name) || name.split(/[/\\]/).includes('..')) {
    throw new Error(`${name} is not a safe name`);
  }

  await mkdir(dirname(join(folder, name)), { recursive: true });
  await writeFile(join(folder, name), content);
}

// reads the table at the end of a zip archive
async function listZip(get, url) {
  // ends the archive, with a comment of 65535 bytes at most
  const tail = await get(-65557);
  const end = tail.lastIndexOf(Buffer.from('PK\x05\x06', 'latin1'));
  if (end < 0 || tail.readUInt32LE(end + 16) === 0xffffffff) {
    throw new Error(`${url} is not a zip archive that this script can read`);
  }

  const size = tail.readUInt32LE(end + 12);
  const start = tail.readUInt32LE(end + 16);
  const table = await get(start, start + size - 1);
  const entries = new Map();
  for (let at = 0; at < size;) {
    const [name, extra, comment] = [28, 30, 32].map(field => table.readUInt16LE(at + field));
    entries.set(table.toString('utf8', at + 46, at + 46 + name), {
      method: table.readUInt16LE(at + 10), crc: table.readUInt32LE(at + 16), packed: table.readUInt32LE(at + 20), size: table.readUInt32LE(at + 24), start: table.readUInt32LE(at + 42),
    });
    at += 46 + name + extra + comment;
  }

  return entries;
}

async function download(pack, library) {
  if (await isCurrent(pack, library)) {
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
    if (pack.collect) {
      await pack.collect(clone);
      await writeFile(join(clone, '.version'), getVersion(pack));
      await rm(target, { recursive: true, force: true });
      await rename(clone, target);
      console.log(`${pack.name}: done`);
      return;
    }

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
      const files = names.split('\0').filter(line => line.startsWith('H ')).map(line => line.slice(2));
      // takes only what the scene draws, because a game keeps thousands of images that it does not need
      const wanted = pack.choose ? new Set(await pack.choose(clone, files)) : null;
      for (const file of wanted ? files.filter(name => !wanted.has(name)) : []) {
        await rm(join(clone, file), { force: true });
      }

      await downloadLargeFiles(pack, clone, wanted ? files.filter(name => wanted.has(name)) : files);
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

/**
 * Downloads the packs that are missing or have changed, and tells if all of them are there.
 */
export async function downloadAll(packs, library) {
  await mkdir(library, { recursive: true });
  const queue = [...packs];
  let failures = 0;
  await Promise.all(Array.from({ length: parallelDownloads }, async () => {
    for (let pack = queue.shift(); pack; pack = queue.shift()) {
      try {
        await download(pack, library);
      } catch (error) {
        failures++;
        console.error(`${pack.name}: failed, ${error.stderr?.trim() || error.message}`);
      }
    }
  }));

  if (failures > 0) {
    console.error('Run the command again to retry: the packs that are done are kept.');
    process.exitCode = 1;
  }

  return failures === 0;
}
