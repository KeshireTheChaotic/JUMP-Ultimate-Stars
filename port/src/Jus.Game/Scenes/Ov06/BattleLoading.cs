namespace Jus.Game.Scenes.Ov06;

/// <summary>The first part of Battle_Add 0x0214CD20: the loading icon (<see cref="Net.Comm.CommWrapLoading"/>), two engine
/// frames (FUN_02087F20 calls DAT_020A0E18 twice) with the screens black, then the battle is built and the icon hidden.</summary>
public sealed class BattleLoading : ISceneLoader
{
    private readonly JusGame _game;
    private readonly Func<ISceneTask> _create;
    private int _frames;

    public BattleLoading(JusGame game, Func<ISceneTask> create)
    {
        _game = game;
        _create = create;
        game.Platform.TopScreen.Brightness = game.Platform.BottomScreen.Brightness = 0;      // FUN_0207379C
        var comm = game.Comm.Wrappers;
        comm.Loading.BeginLoad(comm.Antenna.Shown);
    }

    public bool Finished => false;

    public void Update()
    {
        _frames++;
        _game.Platform.TopScreen.Clear(0xFF000000);
        _game.Platform.BottomScreen.Clear(0xFF000000);
    }

    public ISceneTask? TakeScene()
    {
        if (_frames < 2) return null;
        var scene = _create();
        _game.Comm.Wrappers.Loading.EndLoad();
        return scene;
    }
}
