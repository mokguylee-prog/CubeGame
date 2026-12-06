using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using CubeGame.Avalonia;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;
using CubeGame.Avalonia.UI;

namespace CubeGame.Tests;

public partial class LayerControlTests
{
    [Theory]
    [InlineData(LblStartMode.FromBeginning)]
    [InlineData(LblStartMode.NearestStage)]
    [InlineData(null)]
    public Task Lbl_choice_dialog_displays_detected_progress_and_returns_only_the_selected_strategy(LblStartMode? choice)
        => session.Session.Dispatch(() =>
    {
        if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
        var owner = new Window { Width = 1160, Height = 900 };
        owner.Show();
        var dialog = new LblSolveChoiceWindow("LBL 5단계까지 완료 · 6단계부터 계산할 수 있습니다.");
        try
        {
            Task<LblStartMode?> selected = dialog.ShowDialog<LblStartMode?>(owner);
            dialog.UpdateLayout();
            Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), text => text.Text?.Contains("6단계부터") == true);
            var button = dialog.GetVisualDescendants().OfType<Button>().Single(button =>
                choice is null ? Equals(button.Content, "취소") : Equals(button.Tag, choice));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(selected.IsCompleted);
            Assert.Equal(choice, selected.GetAwaiter().GetResult());
        }
        finally { dialog.Close(); owner.Close(); }
    }, CancellationToken.None);

    [Fact]
    public Task Cancelling_the_actual_lbl_solve_prompt_preserves_the_cube_and_prepared_sequence()
        => session.Session.Dispatch(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-lbl-choice-" + Guid.NewGuid());
        MainWindow? window = null;
        try
        {
            if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
            var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
            foreach (var move in RubikNotation.Parse("R' F R' B2 R F' R' B2 R2")) cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            CubeStateStore.Save(cube, new CubeRenderer(), directory);
            window = new MainWindow(directory); window.Show(); window.UpdateLayout();
            window.GetVisualDescendants().OfType<RadioButton>().Single(button => Equals(button.Content, "LBL 방식으로 풀기")).IsChecked = true;
            var solver = (SolveController)typeof(MainWindow).GetField("_solver", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            solver.QueueFromNotation("U U'", WindowCube(window)); solver.StopSolving();
            string notation = solver.SolutionNotation;
            string before = CubeStateCodec.Fingerprint(WindowCube(window));
            window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "풀기"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var dialog = window.OwnedWindows.OfType<LblSolveChoiceWindow>().Single();
            Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), text => text.Text?.Contains("6단계부터") == true);
            dialog.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "취소"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal(before, CubeStateCodec.Fingerprint(WindowCube(window)));
            Assert.Equal(notation, solver.SolutionNotation);
            Assert.False(solver.IsRunning);
        }
        finally
        {
            window?.Close();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }, CancellationToken.None);
}
