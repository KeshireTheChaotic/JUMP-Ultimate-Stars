"""AI overlay: Inspector section for the move's attack data (chr/ai AIPM, read-only)."""
from app import theme as T
from jus_formats import battleai


def render_ai_profile(editor, ins):
    block = editor._ai_block()
    ins.section('AI attack areas')
    if block is None:
        ins.text('The computer player has no attack data for this animation.')
        return
    for k, rec in enumerate(block.records):
        first, last = rec.active
        x0, y0, x1, y1 = rec.rect
        text = f'({x0}, {y0}) to ({x1}, {y1})\nframes {first}–{last} · power {rec.power} · {rec.reach} range'
        if rec.status:
            text += f' · status {rec.status}'
        if k >= battleai.PROBE_RECORDS:
            text += '\nNot used when the AI checks its reach.'
        ins.value(f'Area {k + 1}', text)
    if not block.records:
        ins.value('Areas', 'None stored for this animation', colour=T.MUTED)
    ins.evidence('AI attack data', 'Direct',
                 f'chr/ai/<id>.bin block for input selector {block.selector}; overlay 11 '
                 'BattleAIDeck_Create 0x02174330 and 0x02175AD0 (active frames, both ends included); '
                 f'the reach probe 0x021751CC reads the first {battleai.PROBE_RECORDS} areas. '
                 'Areas face right; the game mirrors them with the character.')
