"""Structural Nintendo DS filesystem containers and child-ROM icon assets.

No ARM execution, SDK code, game executable or embedded asset is required.
The DWC utility uses its own four-word FNT/FAT header, not an NDS ROM header.
"""
from dataclasses import dataclass
from struct import unpack_from

@dataclass(frozen=True)
class Member:
    file_id: int
    name: str | None
    start: int
    end: int

@dataclass(frozen=True)
class Filesystem:
    source: bytes
    fnt_offset: int
    fnt_size: int
    fat_offset: int
    fat_size: int
    members: tuple[Member,...]

    def read(self, file_id):
        m=self.members[file_id]
        return self.source[m.start:m.end]

    def build(self):
        return self.source

def _parse(data, fo, fs, ao, az):
    if any(o<0 or z<0 or o+z>len(data) for o,z in ((fo,fs),(ao,az))) or az%8:
        raise ValueError('invalid NitroFS table extents')
    names={}
    if fs>=8:
        fnt=data[fo:fo+fs]
        count=unpack_from('<H',fnt,6)[0]
        if not 1<=count<=4096 or count*8>fs:
            raise ValueError('invalid FNT directory table')
        seen=set()
        def visit(d,prefix):
            if d in seen or not 0<=d<count:
                raise ValueError('cyclic or invalid directory')
            seen.add(d)
            p,fid,_=unpack_from('<IHH',fnt,d*8)
            if not count*8<=p<fs:
                raise ValueError('invalid FNT subtable offset')
            while p<fs:
                tag=fnt[p];p+=1
                if not tag:return
                size=tag&127
                if not size or p+size>fs:raise ValueError('truncated FNT name')
                name=fnt[p:p+size].decode('ascii','surrogateescape');p+=size
                if tag&128:
                    if p+2>fs:raise ValueError('truncated FNT directory id')
                    sub=unpack_from('<H',fnt,p)[0];p+=2
                    if sub<0xF000:raise ValueError('invalid FNT directory id')
                    visit(sub-0xF000,prefix+name+'/')
                else:
                    if fid in names or fid>=az//8:raise ValueError('invalid FNT file id')
                    names[fid]=prefix+name;fid+=1
            raise ValueError('unterminated FNT subtable')
        # A zero-file child ROM may carry a one-byte empty root terminator.
        visit(0,'')
    elif fs:
        raise ValueError('truncated FNT')
    members=[]
    for i in range(az//8):
        start,end=unpack_from('<II',data,ao+8*i)
        if not 0<=start<=end<=len(data):raise ValueError('invalid FAT extent')
        members.append(Member(i,names.get(i),start,end))
    return Filesystem(bytes(data),fo,fs,ao,az,tuple(members))

def parse_utility(data: bytes):
    if len(data)<16:raise ValueError('truncated DWC header')
    return _parse(data,*unpack_from('<4I',data))

def parse_rom(data: bytes):
    if len(data)<0x200:raise ValueError('truncated NDS header')
    return _parse(data,*unpack_from('<4I',data,0x40))

def parse_icon(data: bytes):
    """32x32 tiled 4bpp icon: 16 consecutive 32-byte tiles."""
    if len(data)!=512:raise ValueError('invalid icon size')
    return tuple(data[i:i+32] for i in range(0,512,32))

def parse_icon_palette(data: bytes):
    if len(data)!=32:raise ValueError('invalid icon palette size')
    return unpack_from('<16H',data)

