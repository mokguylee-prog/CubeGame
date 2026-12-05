namespace CubeGame.Avalonia.Game;

public class GameState
{
    public bool AutoRotate { get; private set; } = true;

    public void ToggleAutoRotate()
    {
        AutoRotate = !AutoRotate;
    }
}
