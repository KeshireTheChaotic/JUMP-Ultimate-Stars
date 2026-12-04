"""Wire schemas for stroke recognition assets and counted palette scripts.

No recognizer or game execution code. Unverified fields retain numeric names.
"""
from dataclasses import dataclass
from struct import Struct, pack, unpack_from

@dataclass(frozen=True)
class PassMarks:
    pairs: tuple[tuple[int,int],...]
    def build(self):
        return pack('<I',len(self.pairs))+b''.join(pack('<II',*r) for r in self.pairs)

def parse_passmarks(data):
    if len(data)<4:raise ValueError('truncated PassMark count')
    n=unpack_from('<I',data)[0]
    if len(data)!=4+8*n:raise ValueError('invalid PassMark extent')
    return PassMarks(tuple(Struct('<II').iter_unpack(data[4:])))

@dataclass(frozen=True)
class Pattern:
    header_word1: int
    header_word3: int
    header_word4: int
    points: tuple[tuple[int,int],...]
    prototypes: tuple[tuple[int,int,int,int,int,int,int],...]
    identifiers: tuple[int,...]
    def build(self):
        if len(self.identifiers)!=self.header_word3:
            raise ValueError('identifier count mismatch')
        return (pack('<5I',len(self.points),self.header_word1,len(self.prototypes),
                     self.header_word3,self.header_word4)
                +b''.join(pack('<hh',*p) for p in self.points)
                +b''.join(pack('<5I2H',*p) for p in self.prototypes)
                +b''.join(pack('<I',i) for i in self.identifiers))

def parse_pattern(data):
    if len(data)<20:raise ValueError('truncated pattern header')
    points,w1,protos,w3,w4=unpack_from('<5I',data)
    # 02151570 establishes point/prototype strides and identifier start.
    # Identifier count at +0x0C is a corpus-supported interpretation.
    a=20+points*4;b=a+protos*24
    if b+w3*4!=len(data):raise ValueError('invalid pattern section extents')
    return Pattern(w1,w3,w4,tuple(Struct('<hh').iter_unpack(data[20:a])),
                   tuple(Struct('<5I2H').iter_unpack(data[a:b])),
                   tuple(x[0] for x in Struct('<I').iter_unpack(data[b:])))

@dataclass(frozen=True)
class PaletteScript:
    rows: tuple[tuple[int,int,int,int],...]
    def build(self):
        return pack('<I',len(self.rows))+b''.join(pack('<BBHI',*r) for r in self.rows)

def parse_palette(data):
    if len(data)<4:raise ValueError('truncated palette count')
    n=unpack_from('<I',data)[0]
    if len(data)!=4+8*n:raise ValueError('invalid palette script extent')
    return PaletteScript(tuple(Struct('<BBHI').iter_unpack(data[4:])))

