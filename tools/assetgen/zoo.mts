/**
 * Northern Frontier wildlife, generated with BadZoo (not modified; imported from a sibling checkout).
 *   BADZOO=/path/to/BadZoo npx tsx zoo.ts <outDir>
 * Species BadZoo lacks are recipe patches over its closest preset.
 */
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
const Z = process.env.BADZOO ?? '../../../refs/BadZoo';
const { generateAnimal } = await import(`${Z}/src/core/animal.ts`);
const { presetRecipe } = await import(`${Z}/src/core/species.ts`);
const { mergeRecipe } = await import(`${Z}/src/core/recipe.ts`);
const { exportGlb } = await import(`${Z}/src/export/gltf.ts`);

type Def = { base: string; seed?: number; patch?: any };
const ANIMALS: Record<string, Def> = {
  moose: { base: 'moose' },
  reindeer: { base: 'deer', patch: { scale: 0.95, body: { length: 0.78, chestDepth: 0.42, chestWidth: 0.18 }, legs: { front: 0.6, hind: 0.64, thickness: 0.05 }, neck: { thickness: 0.1 },
    horns: { kind: 'antlers', length: 0.7, thickness: 0.024 }, coat: { base: '#7b7062', belly: '#e6e1d6', countershade: 0.55, horn: '#d8c7a4', muzzle: '#d9d2c4', socks: 0.3, sockColor: '#e6e1d6' } } },
  reddeer: { base: 'deer', patch: { scale: 1.12, coat: { base: '#7e4a2c', belly: '#c7a888', horn: '#bfa47c' }, horns: { kind: 'antlers', length: 0.62, thickness: 0.024 } } },
  roedeer: { base: 'deer', patch: { scale: 0.68, horns: { kind: 'antlers', length: 0.2, thickness: 0.016 }, coat: { base: '#a0633a', belly: '#e9ddc9', tailTip: '#f4eee6' } } },
  boar: { base: 'boar' },
  bear: { base: 'bear', patch: { scale: 1.08, coat: { base: '#4e3322', belly: '#3f2a1c', muzzle: '#7a5a3c' } } },
  wolf: { base: 'wolf', patch: { scale: 1.05, coat: { base: '#8a8478', belly: '#e0dbd0', patternColor: '#55504a' } } },
  fox: { base: 'fox' },
  lynx: { base: 'cat', patch: { name: 'Lynx', scale: 2.3, legs: { front: 0.21, hind: 0.24, thickness: 0.024, footSize: 1.25 }, tail: { length: 0.06, thickness: 0.018, brush: 1.2, lift: -20, curl: 0 },
    ears: { length: 0.058, width: 0.04, tip: 1.0, spread: 18 }, head: { cheeks: 1.6 },
    coat: { base: '#a8916c', belly: '#ece3d2', countershade: 0.5, pattern: 'spots', patternColor: '#4a3a2a', patternAmount: 0.35, earTip: '#1e1a16', tailTip: '#1e1a16' } } },
  hare: { base: 'cat', patch: { name: 'Hare', scale: 1.55, body: { length: 0.22, chestDepth: 0.11, haunch: 1.4 }, legs: { front: 0.14, hind: 0.21, thickness: 0.014 }, neck: { length: 0.04, angle: 40 },
    head: { size: 0.04, muzzleLength: 0.03, muzzleTaper: 0.8 }, ears: { length: 0.11, width: 0.03, tip: 0.3, spread: 8, tilt: -10, side: 0.2 }, tail: { length: 0.03, thickness: 0.02, brush: 1.6, lift: 40, curl: 0 },
    eyes: { color: '#3a2412', pupil: 'round' }, coat: { base: '#8c7a62', belly: '#ece6da', countershade: 0.5, pattern: 'solid', earTip: '#2a2420', tailTip: '#f4f2ee' } } },
  beaver: { base: 'bear', patch: { name: 'Beaver', scale: 0.36, body: { hump: 0.2, belly: 0.5 }, legs: { front: 0.3, hind: 0.32 }, tail: { length: 0.5, thickness: 0.09, brush: 0.6, lift: -80, curl: 0 },
    ears: { length: 0.03, width: 0.035 }, coat: { base: '#5a3a22', belly: '#4a3020', muzzle: '#4a3020' } } },
  duck: { base: 'duck', patch: { coat: { patternAmount: 0.9 } } },
  goose: { base: 'duck', patch: { name: 'Goose', scale: 1.7, neck: { length: 0.2, thickness: 0.034, angle: 72 },
    coat: { base: '#8f887a', belly: '#d8d2c4', pattern: 'split', patternColor: '#1e1c1a', patternAmount: 0.6, beak: '#2a2622', hoof: '#2a2622', sockColor: '#2a2622', wing: '#6e675c', tail: '#2a2622' } } },
  grouse: { base: 'chicken', patch: { name: 'Grouse', scale: 0.85, coat: { base: '#7a6248', belly: '#a89070', pattern: 'spots', patternColor: '#3a2a1c', patternAmount: 0.4, wing: '#6a5440', tail: '#3a2a1c' }, head: { crest: 0 } } },
  capercaillie: { base: 'chicken', patch: { name: 'Capercaillie', scale: 1.4, coat: { base: '#2e2c2a', belly: '#3a3634', pattern: 'solid', wing: '#4a3a2a', tail: '#1e1c1a', beak: '#e8e0c8' }, head: { crest: 0 }, tail: { fan: 0.9 } } },
  laika: { base: 'husky', patch: { name: 'Laika', coat: { base: '#e8dcc4', belly: '#f6f1e6', patternColor: '#b08a5a', patternAmount: 0.45 }, eyes: { color: '#6a4a24' } } },
  // fish (shown when caught / in hand)
  trout: { base: 'trout' },
  grayling: { base: 'trout', patch: { name: 'Grayling', fins: { dorsal: 0.05 }, coat: { base: '#7a8090', belly: '#e2e4ea', pattern: 'spots', patternColor: '#2a2a32', patternAmount: 0.08 } } },
  pike: { base: 'trout', patch: { name: 'Pike', scale: 5.5, body: { length: 0.2, chestDepth: 0.05, chestWidth: 0.026 }, head: { muzzleLength: 0.045 },
    coat: { base: '#4e6238', belly: '#e0dcbc', pattern: 'spots', patternColor: '#c8c890', patternAmount: 0.3, fin: '#8a6a3a' } } },
  perch: { base: 'trout', patch: { name: 'Perch', scale: 2.2, body: { chestDepth: 0.075 }, coat: { base: '#6a7a3a', belly: '#e8dcb0', pattern: 'stripes', patternColor: '#2a3018', patternAmount: 0.5, fin: '#d86a2a' } } },
  char: { base: 'trout', patch: { name: 'Arctic char', scale: 4, coat: { base: '#4a5a62', belly: '#e0763a', pattern: 'spots', patternColor: '#f0c8a8', patternAmount: 0.18, fin: '#d8603a' } } },
};

const out = process.argv[2] ?? 'out/animals';
mkdirSync(out, { recursive: true });
for (const [id, d] of Object.entries(ANIMALS)) {
  let rc = presetRecipe(d.base, d.seed ?? 7);
  if (d.patch) rc = mergeRecipe(rc, d.patch);
  rc.species = d.base; // gait/clip rules key off the base species
  const an = generateAnimal(rc);
  const glb = exportGlb(an);
  writeFileSync(join(out, `${id}.glb`), glb);
  console.log(`${id.padEnd(13)} ${(glb.length / 1024).toFixed(0).padStart(5)} KB  h=${an.stats.height.toFixed(2)}m`);
}
