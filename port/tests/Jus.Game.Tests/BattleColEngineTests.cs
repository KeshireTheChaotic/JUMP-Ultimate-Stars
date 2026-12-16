using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>The battle collision engine (BattleColEngine.cs: FUN_0207B414 / 0207B7F0 / 0207BAC8 and the collision
/// props 0x0207A098 / 0x02079F08 / 0x0207A2F4 / 0x0207A424 / 0x0207A5A4).</summary>
public sealed class BattleColEngineTests
{
    private sealed class Obj
    {
        public int X, Y;                                       // px
        public BattleColObj Col = null!;
        public BattleColProps Props = null!;
    }

    private static Obj Make(BattleColManager man, int x, int y, uint mask14Hurt = 0)
    {
        var o = new Obj { X = x, Y = y };
        var owner = new BattleHitObject();
        o.Col = new BattleColObj { Owner = owner, Position = () => (o.X << 12, o.Y << 12) };
        man.Objects.Add(o.Col);
        o.Props = new BattleColProps(man, o.Col,
            node => new BattleHitBox { Owner = owner, Flags14 = 0x20000000, Flags1C = mask14Hurt },
            () => (false, false));
        return o;
    }

    private static void Box(Obj o, int slot, short type, short l, short t, short r, short b)
    {
        o.Props.SetType(slot, type);
        o.Props.SetRect(slot, l, t, r, b);
        o.Props.SetEnable(slot, true);
    }

    [Fact]
    public void TouchingBoxesMakeContactsThatContinue()
    {
        var man = new BattleColManager();
        var a = Make(man, 100, 100);
        var b = Make(man, 116, 100);
        Box(a, 0, 0, -8, -16, 8, 0);                           // x 92..108 (half 8)
        Box(b, 0, 0, -8, -16, 8, 0);                           // x 108..124: edges touch → inclusive overlap
        man.Step();
        var first = a.Col.Contacts.Select(c => c.Flags).ToArray();
        Assert.Contains((byte)0, first);                      // rect contact, new (2 cleared after settling)
        Assert.Contains((byte)4, first);                      // node contact
        man.Step();
        Assert.All(a.Col.Contacts, c => Assert.Equal(1, c.Flags & 1));   // continuing
        b.X = 200;
        man.Step();
        Assert.Empty(a.Col.Contacts);                         // not renewed → freed
    }

    [Fact]
    public void TheMaskFilterSkipsPairs()
    {
        var man = new BattleColManager();
        var a = Make(man, 100, 100, mask14Hurt: 0x20000000);   // A +0x14 & B +0x10 (0x20000000) ≠ 0
        var b = Make(man, 104, 100);
        Box(a, 0, 0, -8, -16, 8, 0);
        Box(b, 0, 0, -8, -16, 8, 0);
        man.Step();
        Assert.Empty(a.Col.Contacts);
        Assert.NotEmpty(b.Col.Contacts);
    }

    [Fact]
    public void SlotsOfOneTypeShareAWork()
    {
        var man = new BattleColManager();
        var a = Make(man, 100, 100);
        Box(a, 0, 0x100, 0, -8, 8, 0);
        Box(a, 1, 0x100, 8, -8, 16, 0);
        Assert.Single(a.Col.Works);
        Assert.Equal(2, a.Col.Works[0].Count);
        a.Props.SetEnable(0, false);
        Assert.Equal(1, a.Col.Works[0].Count);
        Assert.Equal(1, a.Col.Works[0].Flags18 & 1);
        a.Props.SetEnable(1, false);
        Assert.Equal(0, a.Col.Works[0].Count);
        Assert.Equal(0, a.Col.Works[0].Flags18 & 1);            // FUN_0207B2D0(node, 0)
    }
    [Fact]
    public void APropsResetDeletesNodesInTheManagersMask()
    {
        var man = new BattleColManager();
        var o = new Obj { X = 100, Y = 100 };
        var owner = new BattleHitObject();
        var records = new List<BattleHitBox>();
        o.Col = new BattleColObj { Owner = owner, Position = () => (o.X << 12, o.Y << 12) };
        man.Objects.Add(o.Col);
        // type 2 gets 0x40000000 (0x0209FB84[2]), type 0 the hurt bit only
        o.Props = new BattleColProps(man, o.Col, node =>
        {
            var r = new BattleHitBox { Owner = owner, Flags14 = node.Type == 2 ? 0x40000000u : 0x20000000u, List = records };
            records.Add(r);
            return r;
        }, () => (false, false));
        Box(o, 0, 0, -8, -16, 8, 0);
        Box(o, 1, 2, -4, -4, 4, 4);
        Assert.Equal(2, o.Col.Works.Count);
        o.Props.Reset();                                       // FUN_0207A878 → FUN_0207B274 / FUN_0207B1C0
        Assert.Single(o.Col.Works);                            // the type-2 node is gone, the type-0 node kept
        Assert.Equal(0, o.Col.Works[0].Type);
        Assert.Single(records);                                // FUN_0207D858 unlinked its record
        Box(o, 1, 2, -4, -4, 4, 4);                            // the next motion makes a new node
        Assert.Equal(2, o.Col.Works.Count);
        Assert.Equal(2, records.Count);
    }
}
