"""Source-record schemas with no game-runtime dependency or embedded ROM tables."""
from dataclasses import dataclass
from struct import Struct, unpack_from

# Native record strides: 02077768, 02077C0C, 02077CB8,
# 0215FC20, 02158ED0, 02160A48.
SCHEMAS = {
    'bin/ability.bin': '<BBbB',
    'bin/chr_b.bin': '<60s',
    'bin/chr_s.bin': '<20s',
    'bin/exadd.bin': '<hh',
    'bin/state.bin': '<HHhH',
    'bin/clear.bin': '<BBH',
}

@dataclass(frozen=True)
class FixedTable:
    schema: str
    rows: tuple[tuple, ...]

    def build(self):
        st=Struct(self.schema)
        return b''.join(st.pack(*row) for row in self.rows)

def parse(name: str, data: bytes):
    schema=SCHEMAS[name]
    st=Struct(schema)
    if len(data)%st.size:
        raise ValueError('partial fixed table record')
    return FixedTable(schema,tuple(st.iter_unpack(data)))

@dataclass(frozen=True)
class StageTable:
    records: tuple[tuple[int,int,int,int,int], ...]
    strings: bytes

    def build(self):
        st=Struct('<IbBBB')
        return b''.join(st.pack(*r) for r in self.records)+self.strings

    def name_bytes(self, index):
        start=index*8+self.records[index][0]-8*len(self.records)
        if not 0<=start<len(self.strings):
            raise ValueError('stage name pointer out of bounds')
        end=self.strings.find(b'\0',start)
        if end<0:
            raise ValueError('unterminated stage name')
        return self.strings[start:end]

def parse_stage(data: bytes):
    # 8-byte records, self-relative text at +0, signed series at +4.
    # First text pointer also gives the record-table extent.
    if len(data)<8:
        raise ValueError('truncated stage table')
    end=unpack_from('<I',data)[0]
    if end<8 or end%8 or end>len(data):
        raise ValueError('invalid stage table extent')
    obj=StageTable(tuple(Struct('<IbBBB').iter_unpack(data[:end])),data[end:])
    for i in range(len(obj.records)):
        obj.name_bytes(i)
    return obj



@dataclass(frozen=True)
class BattleTextTable:
    records: tuple[tuple[int, ...], ...]
    strings: bytes

    def build(self):
        st=Struct('<53I')
        return b''.join(st.pack(*row) for row in self.records)+self.strings

    def text_bytes(self, row, slot):
        if not 0 <= slot < 51:
            raise ValueError('slot 51/52 are raw words, not validated text pointers')
        raw=self.records[row][slot]
        delta=raw if raw<0x80000000 else raw-0x100000000
        pos=row*212+slot*4+delta-212*len(self.records)
        if not 0<=pos<len(self.strings):
            raise ValueError('battle text pointer out of bounds')
        end=self.strings.find(b'\0',pos)
        if end<0:raise ValueError('unterminated battle text')
        return self.strings[pos:end]

def parse_battle_text(data: bytes):
    # 53 words per record (existing roster.record_names stride).
    # Slots 0-50 resolve to strings in all 74 corpus records.
    # The meanings of words 51 and 52 remain untraced; preserve as u32.
    if len(data)<212:raise ValueError('truncated battle text table')
    end=unpack_from('<I',data)[0]
    if not 212<=end<=len(data) or end%212:
        raise ValueError('invalid battle text table extent')
    result=BattleTextTable(tuple(Struct('<53I').iter_unpack(data[:end])),data[end:])
    for row in range(len(result.records)):
        for slot in range(51):result.text_bytes(row,slot)
    return result


# Raw source records for portable tools: deliberately no collision simulator.
CHARACTER_SCHEMAS = {'col':'<20s','shot':'<32s','effect':'<8s'}

def parse_character(kind, data):
    st=Struct(CHARACTER_SCHEMAS[kind])
    if len(data)%st.size:raise ValueError('partial character record')
    return FixedTable(st.format,tuple(st.iter_unpack(data)))
