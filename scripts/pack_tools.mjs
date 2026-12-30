// Downloads packs of free models from the repositories of their authors, for the scripts of this folder.
// Needs only Node.js and git: git verifies every file, because each pack is pinned to a commit.

import { execFile } from 'node:child_process';
import { createHash } from 'node:crypto';
import { cp, mkdir, open, readdir, readFile, rename, rm, writeFile } from 'node:fs/promises';
import { basename, join } from 'node:path';
import { promisify } from 'node:util';

const run = promisify(execFile);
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
    alphaMode: number('transparency', 0) > 0 ? 'BLEND' : 'OPAQUE',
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
  pack.commit, ...(pack.patterns ?? []), JSON.stringify(pack.renames ?? {}), ...(pack.copies ?? []).map(String),
  ...[pack.fix, pack.choose, pack.collect].filter(step => step).map(String),
  ...(pack.extras ? [JSON.stringify(pack.extras)] : []),
  ...(pack.lfsBatch ? [pack.lfsBatch] : []),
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
  const pointers = [];
  for (const file of files) {
    const handle = await open(join(clone, file));
    const { buffer, bytesRead } = await handle.read(Buffer.alloc(200), 0, 200, 0).finally(() => handle.close());
    const text = buffer.toString('latin1', 0, bytesRead);
    const match = text.match(/^version https:\/\/git-lfs[^\n]*\noid sha256:([0-9a-f]{64})\nsize (\d+)/);
    if (match) {
      pointers.push({ file, hash: match[1], size: Number(match[2]) });
    }
  }

  const urls = new Map();
  if (pack.lfsBatch && pointers.length > 0) {
    const response = await fetch(`${pack.lfsBatch}/objects/batch`, {
      method: 'POST',
      headers: { Accept: 'application/vnd.git-lfs+json', 'Content-Type': 'application/vnd.git-lfs+json' },
      body: JSON.stringify({ operation: 'download', transfers: ['basic'], objects: pointers.map(({ hash, size }) => ({ oid: hash, size })) }),
    });
    if (!response.ok) {
      throw new Error(`${pack.lfsBatch} gives the status ${response.status}`);
    }

    const body = await response.json();
    for (const item of body.objects ?? []) {
      if (item.actions?.download?.href) {
        urls.set(item.oid, item.actions.download.href);
      }
    }
  }

  const queue = [...pointers];
  await Promise.all(Array.from({ length: parallelFiles }, async () => {
    for (let item = queue.shift(); item; item = queue.shift()) {
      const url = urls.get(item.hash) ?? `${pack.lfs}/${pack.commit}/${item.file.split('/').map(encodeURIComponent).join('/')}`;
      const data = await fetchVerified(url, item.hash);
      await writeFile(join(clone, item.file), data);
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

    if (pack.lfs || pack.lfsBatch) {
      const { stdout: names } = await git('ls-files', '-t', '-z');
      const files = names.split('\0').filter(line => line.startsWith('H ')).map(line => line.slice(2));
      // takes only what the scene draws, because a game keeps thousands of images that it does not need
      const wanted = pack.choose ? new Set(await pack.choose(clone, files)) : null;
      for (const file of wanted ? files.filter(name => !wanted.has(name)) : []) {
        await rm(join(clone, file), { force: true });
      }

      await downloadLargeFiles(pack, clone, wanted ? files.filter(name => wanted.has(name)) : files);
    }

    // downloads pinned companion repositories, such as submodules for textures or music
    for (const extra of pack.extras ?? []) {
      const sub = join(clone, `.extra.${Math.random().toString(36).slice(2)}`);
      const subGit = (...args) => run('git', ['-C', sub, ...args], { maxBuffer: 64 * 1024 * 1024, env });
      await mkdir(sub, { recursive: true });
      try {
        await subGit('init', '--quiet');
        await subGit('config', 'core.longpaths', 'true');
        await subGit('config', 'core.autocrlf', 'false');
        await subGit('remote', 'add', 'origin', extra.url);
        await subGit('sparse-checkout', 'set', '--no-cone', ...extra.patterns);
        await subGit('fetch', '--quiet', '--depth', '1', '--filter=blob:none', 'origin', extra.commit);
        await subGit('checkout', '--quiet', extra.commit);
        await rm(join(sub, '.git'), { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
        await cp(join(sub, extra.root ?? '.'), join(content, extra.to), { recursive: true });
      } finally {
        await rm(sub, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
      }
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
