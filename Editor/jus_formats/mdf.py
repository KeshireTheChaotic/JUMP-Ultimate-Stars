"""Standalone MDF comic script wire format; no game runtime or asset dependency.

Evidence: ov02 02157220, 02157988, 02159F24, 02159FE4. The trailing
reference table is corpus-verified, not yet traced to a runtime consumer.
Unknown bytes and padding are retained, never interpreted as gameplay.
"""
from dataclasses import dataclass
from struct import pack, unpack_from

# Numeric identifiers only; no executable game routines.
OPCODE_NAMES = {
    0: "load resource", 1: "position object", 2: "position transition",
    3: "remove object", 4: "object parameter update", 5: "screen effect / shake",
    6: "wait", 10: "select resource variant", 12: "audio control",
    13: "music control", 15: "background layer configuration",
}
OBSERVED_SIZES = {
    0: (28, 32, 36, 40), 1: (12,), 2: (12,), 3: (8,), 4: (12,),
    5: (12,), 6: (8,), 10: (8,), 12: (8,), 13: (8,), 15: (16,),
}


@dataclass(frozen=True)
class Command:
    opcode: int
    reserved: int
    payload: bytes

    @property
    def size(self):
        return 4 + len(self.payload)

    @property
    def resource_name(self):
        """Opcode 0 filename field at record +0x14, if present."""
        if self.opcode != 0 or len(self.payload) < 17:
            return None
        return self.payload[16:].split(b'\0', 1)[0].decode('ascii', 'surrogateescape')

    def operands(self):
        """Return source-backed fields and raw unclassified bytes, not runtime state."""
        p = self.payload
        if self.size not in OBSERVED_SIZES.get(self.opcode, ()):
            return {'raw': p}
        op = self.opcode
        if op == 0:
            fields = {'slot': p[0], 'prefix_raw': p[1:16], 'name_bytes': p[16:]}
            # 0215818C: slots 0..3 load ALTM and index preloaded textures.
            if p[0] < 4:
                fields.update(width_raw=unpack_from('<h',p,2)[0],
                              height_raw=unpack_from('<h',p,4)[0],
                              priority_raw=p[7], origin_y_offset=p[9],
                              layer_index=p[10], texture_index=p[11])
            else:
                fields.update(animation_offset=p[8], animation_base=unpack_from('<I',p,12)[0])
            return fields
        if op in (1, 2):
            slot, flags, x, y, last = unpack_from('<BBhhh', p)
            return {'slot': slot, 'flags': flags, 'x': x, 'y': y,
                    ('duration_raw' if op == 2 else 'word_0a'): last}
        if op == 3:
            return {'slot': p[0], 'raw': p[1:]}
        if op == 4:
            return {'slot': p[0], 'flags': p[1], 'word_06': unpack_from('<h', p, 2)[0],
                    'word_08': unpack_from('<H', p, 4)[0], 'raw': p[6:]}
        if op == 5:
            # 02159358 / 021594C4: bit 5 requests a completion callback.
            return {'value_word': unpack_from('<H',p)[0], 'selector': p[2],
                    'flags': p[3], 'blocking': bool(p[3]&0x20),
                    'effect_arg': p[3]&31, 'word_08': p[4], 'word_09': p[5],
                    'raw': p[6:]}
        if op == 15:
            # 02159B44 (verified ARM binary): three four-byte background rows.
            # vfunc +0x90 receives priority << 10, 0203CFBC receives X/Y size,
            # 0203D478 receives colour/format selector. Preserve native values.
            return {'layers': tuple({'layer': i+1, 'priority_raw': p[i*4],
                                     'width_raw': p[i*4+1], 'height_raw': p[i*4+2],
                                     'format_raw': p[i*4+3]} for i in range(3))}
        if op == 6:
            return {'frames': unpack_from('<h', p)[0], 'raw': p[2:]}
        if op == 10:
            return {'slot': p[0], 'variant': p[1], 'flags': p[2], 'raw': p[3:]}
        if op in (12, 13):
            return {'selector': p[0], 'argument': p[1], 'raw': p[2:]}
        return {'raw': p}

    def build(self):
        if not 0 <= self.opcode <= 255 or not 0 <= self.reserved <= 255:
            raise ValueError('command byte out of range')
        if not 4 <= self.size <= 65535:
            raise ValueError('command size out of range')
        return pack('<BBH', self.opcode, self.reserved, self.size) + self.payload


@dataclass(frozen=True)
class Track:
    commands: tuple[Command, ...]
    header_extra: bytes = b''

    def build(self):
        payload = b''.join(c.build() for c in self.commands)
        start = 8 + len(self.header_extra)
        return pack('<IHH', start + len(payload), len(self.commands), start) + self.header_extra + payload


@dataclass(frozen=True)
class Reference:
    """Trailing resource reference, length excludes four-byte prefix."""
    flags: bytes
    payload: bytes

    @property
    def name(self):
        return self.payload.split(b'\0', 1)[0].decode('ascii', 'surrogateescape')

    def build(self):
        if len(self.flags) != 3 or not 1 <= len(self.payload) <= 255 or b'\0' not in self.payload:
            raise ValueError('invalid reference record')
        return bytes([len(self.payload)]) + self.flags + self.payload


@dataclass(frozen=True)
class Mdf:
    header_word: int
    preload_count: int
    header_byte: int
    texture_names: tuple[bytes, ...]
    name_padding: bytes
    tracks: tuple[Track, ...]
    references: tuple[Reference, ...]

    def build(self):
        """Rebuild wire framing; runtime-safe relocation is not yet established."""
        if not 0 <= self.preload_count <= len(self.texture_names) <= 255:
            raise ValueError('invalid texture/preload count')
        if not 1 <= len(self.tracks) <= 32767 or len(self.references) > 255:
            raise ValueError('invalid track/reference count')
        if any(not 1 <= len(n) <= 127 for n in self.texture_names):
            raise ValueError('invalid texture name length')
        names = b''.join(bytes([len(n)]) + n for n in self.texture_names) + self.name_padding
        tracks = b''.join(t.build() for t in self.tracks)
        start = 12 + len(names)
        end = start + len(tracks)
        if end > 65535:
            raise ValueError('MDF offsets exceed u16')
        return (pack('<HHBBBBHH', len(self.tracks), self.header_word,
                     len(self.texture_names), self.preload_count, len(self.references),
                     self.header_byte, end, start) + names + tracks
                + b''.join(r.build() for r in self.references))


def parse(data: bytes) -> Mdf:
    """Parse complete structural records; reject malformed bounds/counts."""
    data = bytes(data)
    if len(data) < 12:
        raise ValueError('truncated MDF header')
    n, word, nt, preload, nr, flag, end, start = unpack_from('<HHBBBBHH', data)
    if not 1 <= n <= 32767 or preload > nt or not 12 <= start <= end <= len(data):
        raise ValueError('invalid MDF header')
    p = 12
    names = []
    for _ in range(nt):
        if p >= start or not 1 <= data[p] <= 127 or p + 1 + data[p] > start:
            raise ValueError('invalid MDF texture name')
        size = data[p]
        names.append(data[p+1:p+1+size])
        p += 1 + size
    padding = data[p:start]
    p = start
    tracks = []
    for _ in range(n):
        if p + 8 > end:
            raise ValueError('truncated MDF track header')
        size, count, rel = unpack_from('<IHH', data, p)
        if not 8 <= rel <= size or p + size > end or count > 32767:
            raise ValueError('invalid MDF track extent')
        q, limit = p + rel, p + size
        commands = []
        for _ in range(count):
            if q + 4 > limit:
                raise ValueError('truncated MDF instruction')
            opcode, reserved, length = unpack_from('<BBH', data, q)
            if length < 4 or q + length > limit:
                raise ValueError('invalid MDF instruction extent')
            commands.append(Command(opcode, reserved, data[q+4:q+length]))
            q += length
        if q != limit:
            raise ValueError('MDF command count does not cover track')
        tracks.append(Track(tuple(commands), data[p+8:p+rel]))
        p = limit
    if p != end:
        raise ValueError('MDF track count does not cover stream area')
    refs = []
    for _ in range(nr):
        if p + 4 > len(data):
            raise ValueError('truncated MDF reference')
        size = data[p]
        stop = p + 4 + size
        if not size or stop > len(data) or b'\0' not in data[p+4:stop]:
            raise ValueError('invalid MDF reference extent')
        refs.append(Reference(data[p+1:p+4], data[p+4:stop]))
        p = stop
    if p != len(data):
        raise ValueError('unaccounted MDF trailing data')
    return Mdf(word, preload, flag, tuple(names), padding, tuple(tracks), tuple(refs))

