using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary><c>bin/exadd.bin</c> (Battle_CharaParamCreate ov06 0x021614B0: DAT_02172984[2] = the file, [3] = its data):
/// 16 entries of {s16 A, s16 B}, one per ability-object event (FUN_0215FC20 reads entry n at data + n·4, the handler
/// table 0x0217221C has 16 entries). FUN_0215FB88 also takes the default rates from the A values of entries 0–4.</summary>
public sealed class BattleExAddTable(byte[] data)
{
    public static BattleExAddTable Load(IAssetSource assets) => new(assets.Read("bin/exadd.bin"));
    public int Count => data.Length / 4;
    public short A(int n) => BitConverter.ToInt16(data, n * 4);
    public short B(int n) => BitConverter.ToInt16(data, n * 4 + 2);
}

/// <summary>What the ability object reaches outside itself: [0] the deck (chara +0x1B4), [1] chara +0x7C (it reads
/// +0x4D = chara +0xC9 and +0x5B = chara +0xD7), [2] the chara (FUN_0215FB7C from Battle_CharaCreate 0x02156A38).</summary>
public interface IBattleAbilityHost
{
    /// <summary>FUN_020781E4(deck, delta): the koma gauge.</summary>
    void AddGauge(int delta);
    /// <summary>Deck +0x56C (the current koma entry) +0x18 HP and +0x16 max HP.</summary>
    (short Hp, short MaxHp) CurrentHp { get; }
    /// <summary>chara +0xC9: chained attacks (<see cref="BattleFighterCombat.Combo"/>).</summary>
    byte Combo { get; }
    /// <summary>chara +0xD7: hits taken in a row while in damage (<see cref="BattleFighterCombat.Hits0D7"/>).</summary>
    byte HitsInDamage { get; }
    /// <summary>FUN_0215F6E4(chara, 0x230017, 1) then FUN_0207342C(0x7A, 0x55).</summary>
    void AbilityFlash();
}

/// <summary>
/// The battle character's type-1 ability object at chara +0x130 (fields up to +0x6C; FUN_0215FB7C sets [0] deck, [1] chara
/// +0x7C, [2] chara; chara +0x120 holds a pointer to it, FUN_0215FAB8). It is the gauge-gain system: the koma gauge
/// rises from hits dealt, blocked hits, damage taken and the type-1 abilities.
/// <list type="bullet">
/// <item>FUN_0215FAC4 (from FUN_02157114 on create and every koma switch): FUN_0215FB88 reset, the abilities' type
/// handlers (table 0x02172210: type 1 = FUN_0215FB64 → FUN_0215FC20(event = ability +1)), then event 5.</item>
/// <item>FUN_0215FB88: +0x5A = exadd[0].A &lt;&lt; 8 (hit gain), +0x5E = [1].A &lt;&lt; 8 (damage-taken gain), +0x60 =
/// [2].A &lt;&lt; 8 (guard gain), +0x5C = [3].A &lt;&lt; 8 (blocked-hit gain), +0x62 = [4].A &lt;&lt; 8; +0x56/+0x58 =
/// copies of +0x5A/+0x5C; +0xC = 0; +0x12 = 0x1B0; +0x10 = +0x14 = 0.</item>
/// <item>FUN_0215FC20(n): first time only, bit n of +0xC, +0x16 + 2n = exadd[n].A &lt;&lt; 8, +0x36 + 2n = exadd[n].B.</item>
/// <item>FUN_0215FC78(n): when bit n is set, handler 0x0217221C[n](object, n).</item>
/// <item>Helpers: FUN_0215FCA0 (+0x10 = 0), FUN_0215FCAC (+0x14 = 0), FUN_0215FCB8 (+0x66 = +0x5A, +0x68 = +0x5C),
/// FUN_0215FCCC (+0x6A = +0x5E), FUN_0215FCE4(n) (bit n → +0x64 = +0x16 + 2n), FUN_0215FD48 / FD58 / FED8 / FF64
/// = FUN_0215FFA0 on +0x66 / +0x68 / +0x6A / +0x64; FUN_0215FCD8 (+0x6C = +0x60) / FUN_0215FF3C (FUN_0215FFA0 on
/// +0x6C) in the guard state 0x0215EAEC.</item>
/// <item>FUN_0215FFA0(field): when non-zero, add it to the gauge, then halve it (logical, the halfword is loaded
/// unsigned); below 0x100 it becomes 0. So each further hit of one attack gains half.</item>
/// </list>
/// Fields are halfwords like the original; the stores truncate to 16 bits.
/// </summary>
public sealed class BattleAbilityObject
{
    private readonly BattleExAddTable? _exadd;

    /// <summary>[0]/[1]/[2]: the deck, chara +0x7C, the chara (set when the fighter is linked).</summary>
    public IBattleAbilityHost? Host { get; set; }

    public uint Events;             // +0x0C: event bits
    public ushort StandCount;       // +0x10: frames in stand (event 7, FUN_0215FEAC)
    public ushort SinceHelp;        // +0x12: frames since the last help attack (event 15; +1 per frame in FUN_02158B20)
    public ushort NoSwitchCount;    // +0x14: frames since the last koma switch / support call (event 11)
    public readonly ushort[] A = new ushort[16];   // +0x16 + 2n: exadd[n].A << 8
    public readonly ushort[] B = new ushort[16];   // +0x36 + 2n: exadd[n].B
    public ushort BaseHit;          // +0x56
    public ushort BaseBlocked;      // +0x58
    public ushort Hit;              // +0x5A: gain per hit (copied to +0x66 at attack start)
    public ushort Blocked;          // +0x5C: gain per blocked hit (copied to +0x68)
    public ushort Damaged;          // +0x5E: gain when hit (copied to +0x6A)
    public ushort Guard;            // +0x60: gain per hit blocked by this character's guard (copied to +0x6C)
    public ushort Special;          // +0x62: added to +0x5A by event 4
    public ushort Extra;            // +0x64: event 8 / 13 / 14 gain (FUN_0215FCE4)
    public ushort HitLeft;          // +0x66
    public ushort BlockedLeft;      // +0x68
    public ushort DamagedLeft;      // +0x6A
    public ushort GuardLeft;        // +0x6C

    public BattleAbilityObject(BattleExAddTable? exadd) => _exadd = exadd;

    private short ExA(int n) => _exadd is null || n >= _exadd.Count ? (short)0 : _exadd.A(n);
    private short ExB(int n) => _exadd is null || n >= _exadd.Count ? (short)0 : _exadd.B(n);

    /// <summary>FUN_0215FAC4's object part: FUN_0215FB88, FUN_0215FC20 for each type-1 ability (in list order), then
    /// event 5.</summary>
    public void Setup(IEnumerable<int> events)
    {
        Reset();
        foreach (int n in events) SetEvent(n);
        Fire(5);
    }

    /// <summary>FUN_0215FB88.</summary>
    public void Reset()
    {
        Hit = (ushort)(ExA(0) << 8);
        Damaged = (ushort)(ExA(1) << 8);
        Guard = (ushort)(ExA(2) << 8);
        Blocked = (ushort)(ExA(3) << 8);
        Special = (ushort)(ExA(4) << 8);
        BaseHit = Hit;
        BaseBlocked = Blocked;
        Events = 0;
        SinceHelp = 0x1B0;
        StandCount = 0;
        NoSwitchCount = 0;
    }

    /// <summary>FUN_0215FC20(object, n).</summary>
    public void SetEvent(int n)
    {
        n &= 0xFF;
        if ((Events & (1u << n)) != 0) return;
        Events |= 1u << n;
        A[n] = (ushort)(ExA(n) << 8);
        B[n] = (ushort)ExB(n);
    }

    public bool Has(int n) => (Events & (1u << (n & 0xFF))) != 0;

    /// <summary>FUN_0215FC78(object, n): handler table 0x0217221C.</summary>
    public void Fire(int n)
    {
        if (!Has(n)) return;
        switch (n)
        {
            case 4: Special4(); break;                       // FUN_0215FD68
            case 5: Permanent(n); break;                     // FUN_0215FD00
            case 6: Combo6(n); break;                        // FUN_0215FD7C
            case 7: Stand7(n); break;                        // FUN_0215FEAC
            case 8: Damage8(); break;                        // FUN_0215FEE8
            case 9:
            case 12: Host?.AddGauge(A[n]); break;            // FUN_0215FF4C
            case 10: Pinch10(n); break;                      // FUN_0215FE14
            case 11: NoSwitch11(n); break;                   // FUN_0215FF74
            case 13:
            case 14: Pay(ref Extra); break;                  // FUN_0215FF64
            case 15: Help15(n); break;                       // FUN_0215FE7C
            // 0–3: 0x0215FFDC (bx lr)
        }
    }

    /// <summary>FUN_0215FCA0.</summary>
    public void ResetStand() => StandCount = 0;
    /// <summary>FUN_0215FCAC.</summary>
    public void ResetNoSwitch() => NoSwitchCount = 0;
    /// <summary>FUN_0215FCB8 (attack start).</summary>
    public void ArmAttack() { HitLeft = Hit; BlockedLeft = Blocked; }
    /// <summary>FUN_0215FCCC (first hit taken).</summary>
    public void ArmDamage() => DamagedLeft = Damaged;
    /// <summary>FUN_0215FCE4(object, n).</summary>
    public void ArmExtra(int n) { if (Has(n)) Extra = A[n & 0xF]; }
    /// <summary>FUN_0215FD48: gain for a hit dealt.</summary>
    public void PayHit() => Pay(ref HitLeft);
    /// <summary>FUN_0215FD58: gain for a blocked hit.</summary>
    public void PayBlocked() => Pay(ref BlockedLeft);
    /// <summary>FUN_0215FCD8 (guard state entry, 0x0215EAEC): +0x6C = +0x60.</summary>
    public void ArmGuard() => GuardLeft = Guard;
    /// <summary>FUN_0215FF3C: gain for a hit blocked by the guard.</summary>
    public void PayGuard() => Pay(ref GuardLeft);
    /// <summary>FUN_0215FED8: gain for damage taken.</summary>
    public void PayDamaged() => Pay(ref DamagedLeft);

    /// <summary>The +0x142 step of FUN_02158B20 (object +0x12 + 1, at most 0x7FFF).</summary>
    public void Tick()
    {
        SinceHelp++;
        if (SinceHelp > 0x7FFF) SinceHelp = 0x7FFF;
    }

    /// <summary>FUN_0215FFA0(object, field).</summary>
    private void Pay(ref ushort v)
    {
        if (v == 0) return;
        Host?.AddGauge(v);
        v = (ushort)(v >> 1);
        if (v < 0x100) v = 0;
    }

    /// <summary>FUN_0215FD68: +0x5A += +0x62.</summary>
    private void Special4() => Hit = (ushort)(Hit + Special);

    /// <summary>FUN_0215FD00: +0x5A, +0x5C, +0x56, +0x58 each += A[n].</summary>
    private void Permanent(int n)
    {
        Hit = (ushort)(Hit + A[n]);
        Blocked = (ushort)(Blocked + A[n]);
        BaseHit = (ushort)(BaseHit + A[n]);
        BaseBlocked = (ushort)(BaseBlocked + A[n]);
    }

    /// <summary>FUN_0215FD7C: rates back to base; from the third chained attack (chara +0xC9 ≥ 3) both += A[n]; at
    /// exactly 3, the flash unless the previous attack's +0x66/+0x68 still equal the base (+0x56/+0x58).</summary>
    private void Combo6(int n)
    {
        Hit = BaseHit;
        Blocked = BaseBlocked;
        byte combo = Host?.Combo ?? 0;
        if (combo < 3) return;
        Hit = (ushort)(Hit + A[n]);
        Blocked = (ushort)(Blocked + A[n]);
        if (combo != 3) return;
        if (HitLeft == BaseHit && BlockedLeft == BaseBlocked) return;
        Host?.AbilityFlash();
    }

    /// <summary>FUN_0215FEAC: +0x10 counts up to 0x121; from then on every call adds B[n] to the gauge.</summary>
    private void Stand7(int n)
    {
        if (StandCount <= 0x120) { StandCount++; return; }
        Host?.AddGauge(B[n]);
    }

    /// <summary>FUN_0215FEE8: from the third hit in a row in damage (chara +0xD7 ≥ 3, signed byte) pay +0x64; at
    /// exactly 3, the flash.</summary>
    private void Damage8()
    {
        sbyte hits = (sbyte)(Host?.HitsInDamage ?? 0);
        if (hits < 3) return;
        Pay(ref Extra);
        if ((sbyte)(Host?.HitsInDamage ?? 0) == 3) Host?.AbilityFlash();
    }

    /// <summary>FUN_0215FE14: rates back to base; when current HP·100 / max HP (deck +0x56C +0x18 / +0x16, signed
    /// divide FUN_0200D12C) ≤ 25, +0x5A and +0x5C += A[n].</summary>
    private void Pinch10(int n)
    {
        Hit = BaseHit;
        Blocked = BaseBlocked;
        if (Host is null) return;
        var (hp, max) = Host.CurrentHp;
        if (max == 0) return;                                // (a zero max HP would divide by zero in the original)
        if (hp * 100 / max > 0x19) return;
        Hit = (ushort)(Hit + A[n]);
        Blocked = (ushort)(Blocked + A[n]);
    }

    /// <summary>FUN_0215FF74: +0x14 counts up to 0x2D1; from then on every call adds B[n].</summary>
    private void NoSwitch11(int n)
    {
        if (NoSwitchCount <= 0x2D0) { NoSwitchCount++; return; }
        Host?.AddGauge(B[n]);
    }

    /// <summary>FUN_0215FE7C: a help attack within 0x1B0 frames of the previous one adds A[n]; +0x12 = 0.</summary>
    private void Help15(int n)
    {
        if (SinceHelp < 0x1B0) Host?.AddGauge(A[n]);
        SinceHelp = 0;
    }
}
