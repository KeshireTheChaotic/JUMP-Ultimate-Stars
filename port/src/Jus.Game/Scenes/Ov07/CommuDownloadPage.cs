namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenuDwldMemberEnt.cpp (overlay 7; CommuMenuDwldMemberEnt_Add 0x02161EEC), page 6: who has downloaded the game. The
/// original offers ChildRom/JSS2Child.srl over DS Download Play (FUN_0214D66C, FUN_0214D74C) and lists every console that
/// has it (0x0216208C: those with state 3 or more, FUN_0214D51C).
///
/// <para>That program runs on a DS only, so nobody can join in the port: the list keeps the owner's row, the page never
/// gets its OK button, and what follows it is not translated (0x021621E8 start the children, 0x0216231C and 0x02162378 wait
/// for them, 0x02162424 the end with code 5, 0x021622D4 and 0x02162464 the end after an error). Back leads to the menu.</para>
/// </summary>
public sealed class CommuDownloadPage : CommuMemberPage
{
    private readonly CommuMenuScene _menu;

    public CommuDownloadPage(JusGame game, CommuMenuScene menu) : base(game, 4, host: true)
    {
        _menu = menu;
        game.Globals.Battle.SetDefaults();                                             // FUN_02070414
        BitConverter.TryWriteBytes(game.Globals.Battle.Raw.AsSpan(8), 0);              // FUN_0214D74C
        game.Platform.Log("Download Play: no DS can load the game from the port");
        Start();
    }

    /// <summary>0x0216208C, row 0: the console's own name (FUN_0214D7D4(0)).</summary>
    protected override void UpdateMembers()
    {
        Members[0].Valid = true;
        CommuMemberEntPage.OwnName(Game).CopyTo(Members[0].Name);
    }

    protected override IEnumerable<int> Check() => [];

    /// <summary>0x02162128; only the OK button leads here.</summary>
    protected override void Decide() => throw new InvalidOperationException("Download Play has no members");

    /// <summary>0x02162174: FUN_0214D6BC(1) ends the offer and the communication.</summary>
    protected override void Cancel()
    {
        Game.Comm.Close();
        Game.Comm.Wrappers.SleepAllowed = true;                                        // FUN_02086C24
    }

    protected override void Next() => _menu.Page = CommuMenuScene.PageTop;
}
