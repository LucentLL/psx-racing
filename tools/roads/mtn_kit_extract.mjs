// The owner's mountain building kit (Codex, 2026-12-21, Carolina_Fidelity_R3.zip, Models/Mountain/*.glb) made ready for the stage
// builder (Editor/PSXRacingBuilder.MtnKit.cs). The art is his and stays out of the repo: tools/mtn-kit.ps1 runs this into a stage folder.
//   node mtn_kit_extract.mjs <folder of .glb> <stage folder> [<folder of later .glb>]
// The third folder holds models of a later delivery (Carolina_Residential_R4: the farmhouse) that wear the kit's own materials instead of their
// own maps: ADOPT says which, and what their UVs are multiplied by (metres a repeat there / here).
// Writes <stage>/geo/<model>.mkb (geometry in the game's frame: x mirrored, winding turned, v up), <stage>/raw/<texture>_(color|normal|orm).png
// (each distinct embedded map once) and <stage>/mats.json (each model material: its texture, tint, sides, cut-out).
import fs from 'fs'; import path from 'path'; import crypto from 'crypto';
const [src, stage, later] = process.argv.slice(2);
if (!src || !stage) { console.error('usage: mtn_kit_extract.mjs <glb folder> <stage folder>'); process.exit(2); }
fs.mkdirSync(path.join(stage, 'geo'), { recursive: true }); fs.mkdirSync(path.join(stage, 'raw'), { recursive: true });
// materials that share one map, under one texture name; every other material names its own
const TEX = { Pearl: 'mk_trim', Tin: 'mk_trim', Sage: 'mk_trim', Charcoal: 'mk_trim', Brass: 'mk_trim', GreySeal: 'mk_trim',
  Paint: 'mk_paint', Return: 'mk_paint', Oxide: 'mk_paint', Graphite: 'mk_paint', Teal: 'mk_paint', GreenRoof: 'mk_metal', RedRoof: 'mk_metal',
  EMIT_windows: 'mk_sash', EMIT_display: 'mk_stock_a', EMIT_display_R: 'mk_stock_b', EMIT_soffit: 'mk_lampglass', Shingle: 'mk_slate',
  Whitewash: 'mk_stucco', Clapboard: 'mk_lap', Clay: 'mk_pantile', RailCard: 'mk_railcard' };
const texOf = m => TEX[m] || 'mk_' + m.toLowerCase();
const ADOPT = { Clapboard: ['Clapboard', 2], Shingle: ['Shingle', 1.5], Halfdoor: ['Door', 1], Iron: ['Charcoal', 1] };
const glbs = d => fs.readdirSync(d).filter(f => f.endsWith('.glb')).sort();
const mats = {}, tex = {}; let nModels = 0;
for (const { d: dir, f, adopt } of [...glbs(src).map(f => ({ d: src, f })), ...(later && fs.existsSync(later) ? glbs(later).map(f => ({ d: later, f, adopt: true })) : [])]) {
  const b = fs.readFileSync(path.join(dir, f)); const jl = b.readUInt32LE(12);
  const j = JSON.parse(b.subarray(20, 20 + jl).toString('utf8')), bin = b.subarray(20 + jl + 8);
  const view = i => { const v = j.bufferViews[i]; return bin.subarray(v.byteOffset || 0, (v.byteOffset || 0) + v.byteLength); };
  const floats = (ai, n) => { const a = j.accessors[ai], v = j.bufferViews[a.bufferView], o = (v.byteOffset || 0) + (a.byteOffset || 0), st = v.byteStride || n * 4, r = new Float32Array(a.count * n);
    for (let i = 0; i < a.count; i++) for (let c = 0; c < n; c++) r[i * n + c] = bin.readFloatLE(o + i * st + c * 4); return r; };
  const ints = ai => { const a = j.accessors[ai], v = j.bufferViews[a.bufferView], o = (v.byteOffset || 0) + (a.byteOffset || 0), w = a.componentType === 5125 ? 4 : a.componentType === 5123 ? 2 : 1, r = new Int32Array(a.count);
    for (let i = 0; i < a.count; i++) r[i] = w === 4 ? bin.readUInt32LE(o + i * 4) : w === 2 ? bin.readUInt16LE(o + i * 2) : bin[o + i]; return r; };
  for (const m of j.materials) {
    if (m.name === 'COLLISION') continue;
    if (adopt) { const n = (ADOPT[m.name] || [m.name])[0]; if (!mats[n]) throw new Error(`${f}: the kit has no material ${n} for ${m.name}`); continue; }
    const p = m.pbrMetallicRoughness || {}, t = texOf(m.name);
    const rec = { name: m.name, tex: t, tint: (p.baseColorFactor || [1, 1, 1, 1]).slice(0, 4), two: !!m.doubleSided, alpha: m.alphaMode || 'OPAQUE', plain: !p.baseColorTexture };
    if (!mats[m.name]) mats[m.name] = rec;
    for (const [kind, ref] of [['color', p.baseColorTexture], ['normal', m.normalTexture], ['orm', p.metallicRoughnessTexture]]) {
      if (!ref) continue;
      const d = view(j.images[j.textures[ref.index].source].bufferView), k = t + '_' + kind, h = crypto.createHash('sha1').update(d).digest('hex');
      if (tex[k]) { if (tex[k] !== h && kind !== 'orm') console.log(`NOTE ${f} ${m.name}: another ${kind} map for ${t} - the first is kept`); continue; }
      tex[k] = h; fs.writeFileSync(path.join(stage, 'raw', k + '.png'), d);
    }
  }
  // sections: every mesh of the file by its own name's end (LOD0, LOD0_Sign, .. COL)
  const parts = []; const base = path.basename(f, '.glb');
  for (const m of j.meshes) {
    const sec = m.name.replace(base + '_', '').replace(/_body$/, ''); const prims = [];
    for (const p of m.primitives) {
      const P = floats(p.attributes.POSITION, 3), N = p.attributes.NORMAL != null ? floats(p.attributes.NORMAL, 3) : new Float32Array(P.length), nv = P.length / 3;
      const U = p.attributes.TEXCOORD_0 != null ? floats(p.attributes.TEXCOORD_0, 2) : new Float32Array(nv * 2), I = ints(p.indices);
      for (let i = 0; i < nv; i++) { P[i * 3] = -P[i * 3]; N[i * 3] = -N[i * 3]; U[i * 2 + 1] = 1 - U[i * 2 + 1]; }
      for (let i = 0; i + 2 < I.length; i += 3) { const q = I[i + 1]; I[i + 1] = I[i + 2]; I[i + 2] = q; }
      let mat = j.materials[p.material] ? j.materials[p.material].name : 'COLLISION';
      if (adopt) {
        const [n, k] = ADOPT[mat] || [mat, 1]; if (k !== 1) for (let i = 0; i < nv * 2; i++) U[i] *= k;
        // one window a picture there, a sheet of 3 x 2 here: each window takes one of the six
        if (mat === 'EMIT_windows') for (let t = 0; t + 5 < I.length; t += 6) { const q = t / 6, c = (q * 5 + (q >> 2)) % 3, r = (q * 3 + (q >> 1)) % 2;
          for (const i of new Set(I.subarray(t, t + 6))) { U[i * 2] = (c + 0.012 + 0.976 * U[i * 2]) / 3; U[i * 2 + 1] = r * 0.5 + 0.006 + 0.488 * U[i * 2 + 1]; } }
        mat = n;
      }
      prims.push({ mat, nv, P, N, U, I });
    }
    parts.push({ sec, prims });
  }
  const chunks = []; const i32 = v => { const x = Buffer.alloc(4); x.writeInt32LE(v); chunks.push(x); }, str = s => { const x = Buffer.from(s, 'utf8'); i32(x.length); chunks.push(x); };
  const arr = a => chunks.push(Buffer.from(a.buffer, a.byteOffset, a.byteLength));
  i32(0x31424b4d); i32(parts.length);
  for (const s of parts) { str(s.sec); i32(s.prims.length); for (const p of s.prims) { str(p.mat); i32(p.nv); i32(p.I.length); arr(p.P); arr(p.N); arr(p.U); arr(p.I); } }
  fs.writeFileSync(path.join(stage, 'geo', base + '.mkb'), Buffer.concat(chunks)); nModels++;
}
fs.writeFileSync(path.join(stage, 'mats.json'), JSON.stringify({ mats: Object.values(mats) }, null, 1));
console.log(`MTNKIT ${nModels} models, ${Object.keys(mats).length} materials, ${Object.keys(tex).length} maps -> ${stage}`);
