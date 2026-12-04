"""Independent numeric interpretation of MDF transform fields.

Reference: ov02 02158E64, 02158D38, 02159DB4; ARM9 0200D12C.
Returns authored coordinate/scale values, not a DS framebuffer transform.
No ROM code or runtime required. The native routines use signed truncation
and round only when the absolute remainder is strictly greater than half.
"""
from dataclasses import dataclass

ONE=4096

def signed(v,bits):
    mask=(1<<bits)-1
    v&=mask
    return v-(1<<bits) if v&(1<<(bits-1)) else v

def divrem(n,d):
    # 0200D12C zero divisor branch leaves quotient=n and remainder=0.
    if d==0:return n,0
    q=abs(n)//abs(d)
    if (n<0)!=(d<0):q=-q
    return q,n-q*d

def position_delta(current,target,remaining,double=False):
    """One native coordinate step, target in signed integer pixel units."""
    n=signed((target<<12)-current,32)
    if double and remaining>0:n=signed(n*2,32)
    q,r=divrem(divrem(n,ONE)[0],remaining)
    v,_=divrem(n,remaining)
    if abs(r)>(remaining>>1):
        v=signed(v+(ONE if n>0 else -ONE),32)
        v=signed(divrem(v,ONE)[0]<<16,32)>>4
    return signed(v,32)

def scale_delta(current,target,remaining):
    n=signed(target-current,16)
    q,r=divrem(n,remaining)
    if abs(r)>(remaining>>1):q+=1 if n>0 else -1
    return signed(q,16)

@dataclass(frozen=True)
class Position:
    x: int
    y: int
    def step(self,target,remaining,double=False):
        return Position(signed(self.x+position_delta(self.x,target[0],remaining,double),32),
                        signed(self.y+position_delta(self.y,target[1],remaining,double),32))
    @classmethod
    def pixels(cls,x,y):return cls(x<<12,y<<12)
    @property
    def pixel_values(self):return self.x/ONE,self.y/ONE

def position_after(start,target,duration,updates,double=False):
    """Sample N native updates from an explicit starting position.
    This excludes scheduler effects (overlap, removal, track completion).
    The native stored endpoint is snapped on completion; the emitted
    coordinate can differ in double mode, so reject that mode here.
    """
    if duration<1 or not 0<=updates<=duration:raise ValueError('invalid position duration/update count')
    if double:raise ValueError('double-mode endpoint/display distinction unresolved')
    v=start
    for n in range(duration,duration-updates,-1):v=v.step(target,n)
    return v

def scale_after(current,target,duration,updates):
    """Sample explicit scale updates, including the zero-duration dispatch."""
    if duration<0 or not 0<=updates<=max(1,duration):raise ValueError('invalid scale duration/update count')
    for i in range(updates):
        current=(current+scale_delta(current,target,duration-i))&65535
    return current

