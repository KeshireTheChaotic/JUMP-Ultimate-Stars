"""Structural readers for headerless and chunked DWC resources.

Only wire layout; image depth/dimensions, cell flag meanings and font/message
rendering are deliberately left to callers. NCE layout is corpus-derived.
"""
from dataclasses import dataclass
from struct import Struct, pack, unpack_from

@dataclass(frozen=True)
class Words:
    words: tuple[int,...]
    def build(self):
        return b''.join(pack('<H',w) for w in self.words)

def parse_words(data):
    if len(data)%2:raise ValueError('partial 16-bit entry')
    return Words(tuple(w[0] for w in Struct('<H').iter_unpack(data)))

@dataclass(frozen=True)
class Tiles:
    tiles: tuple[bytes,...]
    def build(self):return b''.join(self.tiles)

def parse_tiles(data):
    # 32-byte units; two adjacent units can constitute an 8bpp tile.
    # Actual pixel format is not encoded in the headerless resource.
    if len(data)%32:raise ValueError('partial graphics unit')
    return Tiles(tuple(data[i:i+32] for i in range(0,len(data),32)))

@dataclass(frozen=True)
class Cell:
    flags: int
    entries: tuple[tuple[int,int,int],...]

@dataclass(frozen=True)
class Cells:
    cells: tuple[Cell,...]
    tail: bytes
    def build(self):
        offset=8*len(self.cells)
        heads=[]; bodies=[]
        for c in self.cells:
            heads.append(pack('<HHI',len(c.entries),c.flags,offset))
            b=b''.join(pack('<3H',*a) for a in c.entries)
            bodies.append(b);offset+=len(b)
        return b''.join(heads+bodies)+self.tail

def parse_cells(data):
    if len(data)<8:raise ValueError('truncated NCE header')
    start=unpack_from('<I',data,4)[0]
    if not 8<=start<=len(data) or start%8:raise ValueError('invalid NCE table')
    cells=[];p=start
    for count,flags,offset in Struct('<HHI').iter_unpack(data[:start]):
        end=offset+count*6
        if offset!=p or end>len(data):raise ValueError('invalid NCE entry extent')
        cells.append(Cell(flags,tuple(Struct('<3H').iter_unpack(data[offset:end]))))
        p=end
    if len(data)-p>3:raise ValueError('unexpected NCE trailing data')
    return Cells(tuple(cells),data[p:])

@dataclass(frozen=True)
class Chunk:
    magic: bytes
    payload: bytes
    def build(self):return self.magic+pack('<I',8+len(self.payload))+self.payload

@dataclass(frozen=True)
class ChunkFile:
    header: bytes
    chunks: tuple[Chunk,...]
    def build(self):
        # Preserve header; recalculate declared extent and chunk count.
        body=b''.join(c.build() for c in self.chunks)
        h=bytearray(self.header)
        h[8:12]=pack('<I',len(h)+len(body))
        if h[:8]==b'MESGbmg1':h[12:16]=pack('<I',len(self.chunks))
        else:h[14:16]=pack('<H',len(self.chunks))
        return bytes(h)+body

def parse_chunks(data):
    if len(data)<16:raise ValueError('truncated chunk header')
    if data[:8]==b'MESGbmg1':
        size,count=unpack_from('<II',data,8);start=32
    elif data[:4]==b'RTFN':
        size,start,count=unpack_from('<IHH',data,8)
    else:raise ValueError('unknown chunk magic')
    if size!=len(data) or not 16<=start<=size or count>(size-start)//8:
        raise ValueError('invalid chunk header')
    p=start;chunks=[]
    for _ in range(count):
        if p+8>size:raise ValueError('truncated chunk')
        magic,length=unpack_from('<4sI',data,p)
        if length<8 or p+length>size:raise ValueError('invalid chunk extent')
        chunks.append(Chunk(magic,data[p+8:p+length]));p+=length
    if p!=size:raise ValueError('unaccounted chunk data')
    return ChunkFile(data[:start],tuple(chunks))

