"""Standalone VXDS packet container (not a video/audio bitstream decoder)."""
from dataclasses import dataclass
from struct import pack, unpack_from

@dataclass(frozen=True)
class Packet:
    audio_frames: int
    payload: bytes

    def build(self):
        return pack('<HH', len(self.payload)+2, self.audio_frames) + self.payload

@dataclass(frozen=True)
class Vx:
    width: int
    height: int
    frame_rate_raw: int
    quantizer: int
    sample_rate: int
    audio_streams: int
    max_frame_size: int
    codebook_offset: int
    seek_offset: int
    seek_count: int
    packets: tuple[Packet, ...]
    tail: bytes

    def build(self):
        return (b'VXDS' + pack('<11I', len(self.packets), self.width, self.height,
                self.frame_rate_raw, self.quantizer, self.sample_rate, self.audio_streams,
                self.max_frame_size, self.codebook_offset, self.seek_offset, self.seek_count)
                + b''.join(p.build() for p in self.packets) + self.tail)

def parse(data: bytes) -> Vx:
    if len(data) < 48 or data[:4] != b'VXDS':
        raise ValueError('invalid VXDS header')
    count, *fields = unpack_from('<11I', data, 4)
    if count > (len(data)-48)//4:
        raise ValueError('invalid VXDS packet count')
    p=48
    packets=[]
    for _ in range(count):
        if p+4 > len(data):
            raise ValueError('truncated VXDS packet')
        size, audio = unpack_from('<HH', data, p)
        end=p+2+size
        if size<2 or end>len(data):
            raise ValueError('invalid VXDS packet size')
        packets.append(Packet(audio, bytes(data[p+4:end])))
        p=end
    for off in (fields[7], fields[8]):
        if off > len(data):
            raise ValueError('VXDS offset out of bounds')
    return Vx(*fields, tuple(packets), bytes(data[p:]))

