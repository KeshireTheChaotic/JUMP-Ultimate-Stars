using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// Battle characters shown outside a battle with the effects their motions throw off (speech balloons, flashes, dust): what
/// CommonEffect_Init 0x0206C244 and CharaData_Create (FUN_02074728) set up for a scene.
/// <list type="bullet">
/// <item>CommonEffect_Init(node): the four common effect groups (<see cref="BattleEffects"/>) and the factory of the 'GN  '
/// nodes; effects that do not follow their character hang under <paramref name="parent"/> (DAT_020AFC44).</item>
/// <item>FUN_02074728 for each character: the ids base + 0x38 … from the character's own archive. The variant archive is not
/// loaded (CharaData +0x8F = 0 here). The banks base + 0x40 … + 0x50 it asks for on display 0x0203B404 are the textures of
/// these effects; CharaData_Create's last argument only has the first of them loaded at once (vfunc 0x50(1)), which has no
/// counterpart in the port.</item>
/// <item>The character's 'GN  ' nodes run on its motion's time (<see cref="BattleGenerators"/>).</item>
/// </list>
/// The effects are drawn on the 3D display 0x0203B404 in its draw list, among the scene's own sprites there.
/// </summary>
public sealed class CharaDisplay(JusGame game, ResourceManager res, Widget parent)
{
    private sealed class Chara(Ov06CharaSprite sprite, Widget node, BattleGenerators generators)
    {
        public readonly Ov06CharaSprite Sprite = sprite;
        public readonly Widget Node = node;
        public readonly BattleGenerators Generators = generators;
        public int Starts;
        public bool Playing = true;
    }

    private readonly BattleEffects _effects = new(res, game.Tables, game.Platform.Log);
    private readonly HashSet<int> _templates = [];
    private readonly List<Chara> _charas = [];
    private BattleShotNodeLookup? _nodes;

    public IReadOnlyList<BattleEffect> Effects => _effects.Active;

    /// <param name="node">The character's node (CharaData +8); a child of the parent node.</param>
    public void Add(Ov06CharaSprite sprite, AlmtMotionSet motions, int baseId, Widget node)
    {
        AlodFile? tree = null;
        try { tree = new AlodFile(res.Read(baseId, (byte)'C')); }
        catch (FileNotFoundException) { }
        if (_templates.Add(baseId + 0x38)) _effects.RegisterTemplate(res, baseId + 0x38, ref _nodes, game.Platform.Log);
        _charas.Add(new(sprite, node, new BattleGenerators(motions, tree)));
    }

    /// <summary>FUN_02023894 with vfunc 0x6C on the character's motion node.</summary>
    public void SetMotion(Ov06CharaSprite sprite, int id)
    {
        sprite.SetMotion(id);
        if (_charas.Find(c => c.Sprite == sprite) is not { } chara) return;
        chara.Starts++;
        chara.Playing = true;
    }

    /// <summary>Motion vfunc 0x70 and FUN_0206C650: the motion stands still, its effects are gone.</summary>
    public void Stop(Ov06CharaSprite sprite)
    {
        if (_charas.Find(c => c.Sprite == sprite) is not { } chara) return;
        chara.Playing = false;
        chara.Generators.RemoveAll();
    }

    /// <summary>FUN_0206C650 and FUN_02074608 (the CharaData is destroyed).</summary>
    public void Remove(Ov06CharaSprite sprite)
    {
        Stop(sprite);
        _charas.RemoveAll(c => c.Sprite == sprite);
    }

    /// <summary>The motions, newest first: the effects made in earlier frames, then per character the generators and the motion's
    /// step (an effect made here takes its first step next frame, <see cref="BattleEffects.Step"/>).</summary>
    public void Update()
    {
        _effects.RunTasks();
        _effects.Step();
        foreach (var c in _charas)
        {
            if (!c.Playing) continue;
            c.Generators.Evaluate(c.Sprite.MotionId, c.Starts, c.Sprite.Frame, (node, id) =>
                BattleGenerators.Spawn(_effects, node, id, () => (c.Node.X >> 12, c.Node.Y >> 12), () => c.Sprite.Flipped));
            c.Sprite.Update();
        }
    }

    /// <summary>The effects for the 3D layer's draw list.</summary>
    internal IEnumerable<(Widget Order, BattleTopCompositor.Drawable Drawable)> Drawables()
    {
        var (px, py) = parent.WorldPosition;
        return _effects.Drawables((x, y) => (x + (px >> 12), y + (py >> 12)));
    }

    /// <summary>Bit 0 of the character's word in the arm9 table 0x020924B4 (CharaData +0x8E, FUN_02074728): facing left uses the
    /// second half of its cells (<see cref="Ov06CharaSprite.SetFacing"/>).</summary>
    public static bool FacingSwap(JusGame game, int character) =>
        game.Tables?.BattleCharaNames is { } names && (uint)character < (uint)names.Length && (names[character].Base & 1) != 0;
}
