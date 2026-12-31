// Build the port-owned 4bpp OBJ sheet and its SP01 BoundsIndex motions.
// Run with node tools/build-koma-seals.mjs. No extracted game files needed.
import {writeFileSync} from 'node:fs';

const glyphs = {
  A: ['.####.', '######', '##..##', '######', '######', '##..##', '##..##'],
  B: ['#####.', '##..##', '##..##', '#####.', '##..##', '##..##', '#####.'],
  X: ['##..##', '##..##', '.####.', '..##..', '.####.', '##..##', '##..##'],
  Y: ['##..##', '##..##', '##..##', '.####.', '..##..', '..##..', '..##..'],
  L: ['##....', '##....', '##....', '##....', '##....', '######', '######'],
  R: ['#####.', '######', '##..##', '######', '#####.', '##.##.', '##..##'],
  '+': ['......', '..##..', '..##..', '######', '######', '..##..', '..##..']
};

// Row insets for the outer shadow, silver keyline and face. Palette index zero is clear.
function artwork(slot, small, disabled) {
  const pixels = Buffer.alloc(32 * (small ? 16 : 32));
  const half = small ? 6 : 9;
  const cy = small ? 8 : 16;
  const insets = small ? [5, 3, 2, 1, 1, 1, 1] : [7, 5, 3, 2, 2, 1, 1, 1, 1, 1];
  for (let y = -half; y <= half; ++y) {
    const inset = Math.max(2, insets[half - Math.abs(y)]);
    const row = (cy + y) * 32;
    pixels.fill(1, row + inset, row + 33 - inset);
    pixels.fill(2, row + inset - 1, row + 32 - inset);
    if (Math.abs(y) < half)
      pixels.fill(disabled ? 6 : slot < 4 ? 3 : 4, row + inset, row + 31 - inset);
  }
  const keys = (slot < 4 ? 'L+' : 'R+') + 'ABXY'[slot % 4];
  for (let k = 0; k < 3; ++k) {
    const height = small || k === 1 ? 7 : 9;
    for (let y = 0; y < height; y++) {
      const row = glyphs[keys[k]][Math.floor(y * 7 / height)];
      for (let x = 0; x < 6; ++x)
        if (row[x] === '#') pixels[(cy + y - (height >> 1) - 1) * 32 + 4 + 9 * k + x] = disabled ? 1 : 5;
    }
  }
  const tiles = Buffer.alloc(pixels.length / 2);
  for (let i = 0; i < pixels.length; ++i) {
    const x = i % 32, y = i >> 5;
    const off = (y >> 3) * 256 + (x >> 3) * 64 + (y & 7) * 8 + (x & 7);
    tiles[off >> 1] |= pixels[i] << ((off & 1) * 4);
  }
  return tiles;
}

const count = 24; // menu, disabled menu, placed seals
const bank = Buffer.alloc(10 + 10 * count);
bank.write('DSTX');
bank.set([1, 3, count, 0], 4);
bank.writeUInt16LE(bank.length, 8);
const texture = Buffer.alloc(44);
texture.write('DSIG');
texture.set([1, 0x10, 1, 0, 32, 0], 4);
const palette = [0, 0xcecece, 0x9c9c9c, 0x0063d6, 0xffad00, 0xffffff, 0x737373];
palette.forEach((c, i) => texture.writeUInt16LE((c >> 19) | ((c >> 11 & 31) << 5) | ((c >> 3 & 31) << 10), 12 + i * 2));
const images = [];
const header = 16 + count * 4;
const motions = Buffer.alloc(header + 16 + count * 20);
motions.write('ALMT');
motions.set([1, 0, 1, count, 1], 4);
motions.write('SP01', 12);
motions.writeUInt16LE(header + 2, header);
motions.write('BoundsIndex', header + 2);
let tile = 0;
for (let i = 0; i < count; i++) {
  const small = i >= 16;
  const image = artwork(i % 8, small, i >= 8 && !small);
  images.push(image);
  const cell = 10 + 2 * count + 8 * i;
  bank.writeUInt16LE(cell - 10, 10 + i * 2);
  bank.writeUInt16LE(1, cell);
  bank.writeUInt16LE(tile, cell + 2);
  bank.set([-16, small ? -8 : -16, small ? 6 : 2, 0], cell + 4);
  tile += image.length / 32;
  const offset = header + 16 + i * 20;
  motions.writeUInt32LE(offset, 16 + i * 4);
  motions.writeUInt32LE(0x6f0100 + i, offset);
  motions.set([1, 0, 60, 1, 44, 0, 0, 0, 1, 0, 0, 0, 6, 0, i, 0], offset + 4);
}
texture.writeUInt16LE(tile * 2, 10);
const resource = name => new URL('../src/Jus.Game/Assets/' + name, import.meta.url);
writeFileSync(resource('KomaSeals.dtx'), Buffer.concat([bank, texture, ...images]));
writeFileSync(resource('KomaSeals.amt'), motions);
