# Backlog

1. Draw the other extra layers of glTF, such as the light that a road sign sends back to where it comes from (retroreflection).
2. Color the light of the sun behind the stained glass of The Cathedral: only the glass has colors, and the floor gets plain light.
3. Find music for The Cathedral and San Miguel, which are silent.
4. Look at The Reactor on the gaming PC, near the red robot: the flicker is fixed in `c734e04`, and only checked on the development PC.

## Next hall

The showroom has 24 halls, and the last one is The Cathedral.
The next one is number 25, and the first candidate is *Lone Monk*, from the Blender demo files below.

1. Get the portable version of Blender from blender.org, with its checksum verified, and keep it outside the repository.
   It is not downloaded yet, and Blender was not found on the development PC.
2. Check the license of *Lone Monk*, then try to convert it to glTF.
3. Decide how another PC gets the converted files, because `download_showroom.mjs` cannot convert them without Blender.

The same conversion opens *Secret Deer*, *Scanlands*, *Wanderer* and maybe Jungle Ruins.
Without Blender, the easiest next hall is another people of 0 A.D., such as the Mauryas:

- A town derives from `AncientBuilder`, and `PersiaWorld` is the latest example.
- A change of `ancientActors` alone does not download the pack again: a ground or a sound has to change too, or `showroom/0 AD/.version` has to be deleted.

## High-quality scenes to explore

Open projects with high-craft 3D models and scenery, beyond the packs in `scripts/download_showroom.mjs` and `scripts/download_library.mjs`.

### Medieval, historical and fantasy

- **[Intel New Sponza, the knight](https://www.intel.com/content/www/us/en/developer/topic-technology/graphics-research/samples.html)** (glTF, FBX, USD, 3ds Max; CC-BY 4.0)
  The showroom has the courtyard with its curtains, ivy, trees and candles.
  What is left is the add-on pack of the animated knight.

- **[Intel Jungle Ruins](https://www.intel.com/content/www/us/en/developer/topic-technology/graphics-research/samples.html)** (USD, Blender; CC-BY 4.0)
  Photorealistic ancient stone ruins overgrown by rainforest, built for modern PBR and path tracing.

- **[The Dark Mod](https://www.thedarkmod.com/)** (LWO, ASE, MD5; CC-BY-NC-SA 3.0 assets, GPL v3 code)
  Open-source gothic and medieval stealth game inspired by *Thief*.
  Holds a large library of cathedrals, cobblestone alleys, taverns, manors, guards, torches and interior props.

- **[Blender Demo Files](https://www.blender.org/download/demo-files/)** and **[Blender Studio Films](https://studio.blender.org/films/)** (`.blend`; CC-BY or CC0)
  Free direct downloads include *Secret Deer* (enchanted forest) and *Lone Monk* (stone monastery interior).
  Full film archives for *Spring* (stone spirits and alpine valley) and *Sprite Fright* (dark enchanted woods) are CC-BY 4.0 through a Blender Studio subscription.

- **[0 A.D. full repository](https://gitea.wildfiregames.com/0ad/0ad)** (Collada; CC-BY-SA 3.0)
  The showroom has the Romans, the Ptolemies with the Kushites, the Han and the Persians.
  What is left: Mauryas, Athenians, Spartans, Macedonians, Seleucids, Carthaginians, Iberians, Gauls, Britons and Germans.

### Science fiction and cyberpunk

- **[Blender Studio sci-fi demos and films](https://www.blender.org/download/demo-files/)** (`.blend`; CC-BY or CC0)
  Free direct downloads include *Scanlands* (cyberpunk streetscape) and *Wanderer* (sci-fi desert explorer).
  [Blender Studio](https://studio.blender.org/films/) also holds *Charge* (photorealistic dystopian industrial facility, CC-BY 4.0) and *Tears of Steel* (cyberpunk Amsterdam, CC-BY 3.0).

- **[O3DE Multiplayer Sample](https://github.com/o3de/o3de-multiplayersample-assets)** (FBX, O3DE gems; Apache 2.0 code, partner terms on asset gems)
  Multi-tiered sci-fi starbase built with KitBash3D high-tech architecture and PBR materials.

- **[Unvanquished](https://github.com/UnvanquishedAssets)** (IQM, MD3, BSP; CC-BY-SA assets, GPL v3 code)
  Open-source sci-fi shooter that contrasts industrial space stations and armor against biomechanical alien structures.
  Standout maps include *Parpax*, *Station 15*, *Chasm* and *Perseus*.

- **[Beyond All Reason](https://github.com/beyond-all-reason/Beyond-All-Reason)** (`.s3o`, convertible via Blender; CC-BY-SA 4.0 and CC-BY-NC-ND 4.0)
  Hundreds of cohesive hard-surface sci-fi mechs, hover tanks, warships and orbital factories.

### PBR props and composition study

- **[Poly Haven](https://polyhaven.com/models)** (glTF, `.blend`; CC0)
  Studio-grade photogrammetry props, architectural stonework, lanterns, medieval materials and HDRIs.

- **[NVIDIA da Vinci's Workshop](https://docs.omniverse.nvidia.com/usd/latest/usd_datasets/davinci_workshop.html)** (OpenUSD; NVIDIA Omniverse license)
  Film-grade Renaissance workshop dataset for lighting and prop-dressing study.
