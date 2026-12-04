"""Source-image MDF previews; authored animation time, not game playback."""
from jus_formats import alar, dstx, dsig, sprite
from . import scenes

class AnimationPreview:
    def __init__(self, read_member):
        self.read_member=read_member
        self.cache={}

    def source(self, event):
        if event.resource not in self.cache:
            arc=alar.open_nested(self.read_member(event.resource))
            entries=[e for e in arc.entries if e.ext=='.dtx']
            if len(entries)!=1:
                raise ValueError(f'{event.resource}: ambiguous DSTX source')
            e=entries[0]
            d=dstx.parse(e.payload())
            if d.embedded:
                g=dsig.parse(d.embedded)
            else:
                matches=[x for x in arc.entries if x.ext=='.dig' and x.resource_id==e.resource_id]
                if len(matches)!=1:
                    raise ValueError(f'{event.resource}: ambiguous external texture')
                g=dsig.parse(matches[0].payload())
            self.cache[event.resource]=(d,sprite.SpriteSource(g))
        return self.cache[event.resource]

    def frame(self,event,authored_tick):
        frame=event.bounds_at(authored_tick)
        d,source=self.source(event)
        im,left,top=scenes.render_screen_sprite(d,source,frame)
        return im,left,top,frame

