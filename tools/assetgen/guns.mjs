#!/usr/bin/env node
// Northern Frontier firearms, generated with BadGun (unmodified sibling checkout, built to dist/).
//   BADGUN=/path/to/BadGun node guns.mjs <outDir>
// Ids here must match data/weapons.json in the game.
import { mkdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
const G = resolve(process.env.BADGUN ?? '../../../refs/BadGun');
const { generate, toGLB, buildManifest } = await import(`${G}/dist/index.js`);

const W = {
  toz17:      { archetype: 'rifle', style: 'ww2', seed: 21, optic: 'irons', parts: { receiver: 'boltaction', stock: 'sporter', magazine: 'straight', muzzle: 'none', barrel: 'plain', handguard: 'forend', config: 'standard', bayonet: 'none', underbarrel: 'none', side: 'none' } },
  mosin:      { archetype: 'rifle', style: 'ww2', seed: 3, optic: 'irons', parts: { receiver: 'boltaction', stock: 'military', magazine: 'internal', muzzle: 'crown', handguard: 'forend', config: 'standard', bayonet: 'none', underbarrel: 'none', side: 'none' } },
  mosin_pu:   { archetype: 'sniper', style: 'ww2', seed: 3, optic: 'scope', parts: { receiver: 'boltaction', stock: 'military', magazine: 'internal', muzzle: 'crown', handguard: 'forend', config: 'standard', bayonet: 'none', underbarrel: 'none', side: 'none' } },
  sporter:    { archetype: 'sniper', style: 'modern', seed: 8, optic: 'scope', parts: { receiver: 'hunter', stock: 'sporter', magazine: 'internal', muzzle: 'crown', barrel: 'fluted', handguard: 'bare', config: 'standard', underbarrel: 'none', side: 'none', bayonet: 'none' } },
  magnum:     { archetype: 'sniper', style: 'modern', seed: 14, optic: 'scope', parts: { receiver: 'boltaction', stock: 'thumbhole', magazine: 'straight', muzzle: 'brake', barrel: 'heavy', handguard: 'bare', config: 'standard', underbarrel: 'none', side: 'none', bayonet: 'none' } },
  lever:      { archetype: 'rifle', style: 'ww1', seed: 5, optic: 'irons', parts: { config: 'lever', receiver: 'tubular', stock: 'classic', magazine: 'tube', muzzle: 'none', handguard: 'forend', bayonet: 'none', underbarrel: 'none', side: 'none' } },
  sks:        { archetype: 'rifle', style: 'ww2', seed: 9, optic: 'irons', parts: { receiver: 'plated', stock: 'classic', magazine: 'internal', handguard: 'jacket', muzzle: 'crown', bayonet: 'spike', config: 'standard', underbarrel: 'none', side: 'none' } },
  vepr:       { archetype: 'rifle', style: 'modern', seed: 31, optic: 'reddot', parts: { receiver: 'stamped', stock: 'sporter', magazine: 'straight', handguard: 'slim', muzzle: 'compensator', config: 'standard', bayonet: 'none', underbarrel: 'none', side: 'none' } },
  ak:         { archetype: 'rifle', style: 'vietnam', seed: 2, optic: 'irons', parts: { receiver: 'stamped', stock: 'fixed', magazine: 'curved', handguard: 'jacket', muzzle: 'brake', config: 'standard', bayonet: 'none', underbarrel: 'none', side: 'none' } },
  svd:        { archetype: 'sniper', style: 'vietnam', seed: 6, optic: 'scope', parts: { receiver: 'stamped', stock: 'skeletal', magazine: 'straight', handguard: 'slim', muzzle: 'flash', config: 'standard', bayonet: 'none', underbarrel: 'none', side: 'none' } },
  pipe_rifle: { archetype: 'rifle', style: 'scrap', seed: 4, optic: 'irons' },
  izh43:      { archetype: 'shotgun', style: 'ww2', seed: 12, optic: 'irons', parts: { barrel: 'double', stock: 'classic', handguard: 'splinter', muzzle: 'none', underbarrel: 'none', side: 'none', bayonet: 'none' } },
  izh27:      { archetype: 'shotgun', style: 'modern', seed: 15, optic: 'irons', parts: { barrel: 'overunder', stock: 'sporter', handguard: 'forend', muzzle: 'none', underbarrel: 'none', side: 'none', bayonet: 'none' } },
  sawnoff:    { archetype: 'shotgun', style: 'scrap', seed: 18, optic: 'irons', parts: { barrel: 'double', stock: 'none', muzzle: 'none', handguard: 'taped', underbarrel: 'none', side: 'none', bayonet: 'none' } },
  pump:       { archetype: 'shotgun', style: 'modern', seed: 22, optic: 'irons', parts: { handguard: 'pump', stock: 'fixed', magazine: 'tube', barrel: 'plain', muzzle: 'none', underbarrel: 'none', side: 'none', bayonet: 'none' } },
  saiga:      { archetype: 'shotgun', style: 'vietnam', seed: 25, optic: 'irons', parts: { receiver: 'stamped', stock: 'fixed', magazine: 'straight', handguard: 'slim', muzzle: 'brake', underbarrel: 'none', side: 'none', bayonet: 'none' } },
  ppsh:       { archetype: 'smg', style: 'ww2', seed: 7, optic: 'irons', parts: { magazine: 'drum', barrel: 'shrouded', stock: 'classic', underbarrel: 'none', side: 'none', bayonet: 'none' } },
  kedr:       { archetype: 'smg', style: 'modern', seed: 11, optic: 'irons', parts: { stock: 'wire', magazine: 'straight', underbarrel: 'none', side: 'none', bayonet: 'none' } },
  makarov:    { archetype: 'pistol', style: 'modern', seed: 4, optic: 'irons', parts: { frame: 'service', muzzle: 'none', underbarrel: 'none' } },
  tokarev:    { archetype: 'pistol', style: 'ww2', seed: 9, optic: 'irons', parts: { frame: 'slide', muzzle: 'none', underbarrel: 'none' } },
  nagant:     { archetype: 'revolver', style: 'ww1', seed: 3, optic: 'irons', parts: { frame: 'classic', barrel: 'round', hammer: 'spur' } },
  bigbore:    { archetype: 'revolver', style: 'modern', seed: 7, optic: 'irons', parts: { frame: 'magnum', barrel: 'underlug', hammer: 'spur' } },
  flare:      { archetype: 'pistol', style: 'ww2', seed: 2, optic: 'irons', parts: { frame: 'flare', muzzle: 'none', underbarrel: 'none' } },
  recurve:    { archetype: 'bow', style: 'fantasy', seed: 3, parts: { bow: 'recurve', arrow: 'broadhead' } },
  compound:   { archetype: 'bow', style: 'modern', seed: 5, parts: { bow: 'compound', arrow: 'broadhead' } },
  longbow:    { archetype: 'bow', style: 'scrap', seed: 2, parts: { bow: 'longbow', arrow: 'wooden' } },
  crossbow:   { archetype: 'crossbow', style: 'modern', seed: 6, optic: 'scope' },
};
const out = process.argv[2] ?? 'out/weapons';
mkdirSync(out, { recursive: true });
const meta = {};
for (const [id, rc] of Object.entries(W)) {
  const w = generate(rc);
  const glb = toGLB(w);
  writeFileSync(join(out, `${id}.glb`), glb);
  const m = buildManifest(w);
  meta[id] = { sockets: m.sockets, bounds: m.bounds, interchange: m.interchange ?? null };
  console.log(`${id.padEnd(11)} ${(glb.length / 1024).toFixed(0).padStart(5)} KB`);
}
writeFileSync(join(out, 'weapons.meta.json'), JSON.stringify(meta, null, 1));
