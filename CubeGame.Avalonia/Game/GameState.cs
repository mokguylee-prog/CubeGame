namespace CubeGame.Avalonia.Game;

public class GameState
{
    public bool AutoRotate { get; private set; }

    public void ToggleAutoRotate()
    {
        AutoRotate = !AutoRotate;
    }
}
