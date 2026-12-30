# Animation field controls

Select a node or track in the timeline. Selecting a key also seeks to its frame.
The Inspector shows the frame being edited. On a keyed track without a selected
key, Apply value creates a key at the playhead. Static tracks retain their
whole-move scope. Each applied change has one undo step.

- Position and scale: individual X/Y/Z controls; 20.12 values display in units.
- 2DPos and collision rectangles: component controls plus viewport dragging.
- Alpha (Opacity): entry and slider. DrawPrio (Draw order): number entry.
- Flip, visibility, depth and collision enable: independent checkboxes.
- EffectFlags (Effect options): one check box per option whose effect was traced. Other bits are kept.
- Color: individual stored RGBA components, colour picker and colour swatch.
- CollisionType (Hitbox effect): one list with the shared kinds and the hits of this character.
- Marker (Jump label): kind (label or automatic jump) and number.
- BlendMode and LifeType: numeric values and conservative presets. Unknown
  policies and blend equations are not assigned invented names.
- 2DRot: stored-angle control. PatternNo: frame selector, sharing the runtime
  selector with BoundsIndex; avoid conflicting tracks.

TextureID, BoundsIndex, PatternNo and GenerateID have searchable, paged thumbnail
pickers and selected-resource previews. Images come from decoded source sprites;
effect thumbnails use an early visible authored pose. Missing resources remain
selectable numerically and are marked as lacking an image. Thumbnails do not
simulate conditional combat or projectile behavior.

**+ Property** opens native controls for the initial value and supports either a
key at the current frame or one value for the whole animation. Properties whose
layout is unknown are shown as such and kept; they cannot be typed in as text.

Events (NoteTrack) are edited in the Inspector, or all together with **All events…**.
Every event has a name, and every known argument has its own control (a number, a
list or a check box). Unknown arguments and events keep their stored bytes. There
is no text or hexadecimal editor of events any more; to change data without a
control, export the animations as JSON, edit the file and import it.

Sound events (0x0400–0x0402) have a searchable list of the game's sounds with
**Play** and **Stop**. Sounds that depend on the Koma offer a Koma size to listen
with. Listening never changes an event. The preview is an approximation of the
Nintendo DS sound hardware.

Projectiles are edited from the Inspector of a projectile in the timeline or from
the Archive workspace. The dialog names only the settings whose use was traced for
the projectile's behaviour (`shot_copy.py`); every other byte is kept. Animations
are chosen from pictures.

The AI attack areas (Animation) and AI routes (Level) are overlays behind an **AI**
check box, off by default; AI data is not edited. See `BATTLE_AI_TRACE.md`.
