using Godot;
using System;
using IronfallGodot.Audio;
using IronfallGodot.Core;
using IronfallGodot.UI;
using IronfallGodot.World;

namespace IronfallGodot.Main;

public partial class MainRoot : Node
{
    private MainMenuUI _menu = null!;
    private WorldSession? _activeWorld;
    private GameHudAndMenus? _activeHud;
    private bool _loadingSession;

    public override void _Ready()
    {
        _menu = GetNode<MainMenuUI>("MainMenuUI");
        _menu.PlayRequested += OnPlayRequested;
    }

    public override void _ExitTree()
    {
        if (_menu != null && GodotObject.IsInstanceValid(_menu))
            _menu.PlayRequested -= OnPlayRequested;
        CleanupActiveWorld();
    }

    private void CleanupActiveWorld()
    {
        if (_activeHud != null && GodotObject.IsInstanceValid(_activeHud))
        {
            _activeHud.ReturnToMainMenuRequested -= OnReturnToMenu;
            _activeHud = null;
        }
        if (_activeWorld != null && GodotObject.IsInstanceValid(_activeWorld))
        {
            if (_activeWorld.GetParent() == this)
                RemoveChild(_activeWorld);
            _activeWorld.QueueFree();
            _activeWorld = null;
        }
        if (AudioManager.Instance != null)
            AudioManager.Instance.StopAmbient();
    }

    private async void OnPlayRequested(ServerInfo server, string netMode, string ip, int port)
    {
        if (_loadingSession) return;
        _loadingSession = true;

        try
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;

            CleanupActiveWorld();

            var worldScene = ResourceLoader.Load<PackedScene>("res://scenes/world/World.tscn");
            if (worldScene == null)
                throw new InvalidOperationException("Не удалось загрузить сцену мира (res://scenes/world/World.tscn).");

            _activeWorld = worldScene.Instantiate<WorldSession>();
            AddChild(_activeWorld);

            _activeHud = _activeWorld.GetNode<GameHudAndMenus>("GameHudAndMenus");
            _activeHud.ReturnToMainMenuRequested += OnReturnToMenu;

            await _activeWorld.StartSessionAsync(server, netMode, ip, port, msg =>
            {
                if (GodotObject.IsInstanceValid(_menu))
                    _menu.UpdateLoadingStatus(msg);
            });

            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
            _menu.HideAll();
        }
        catch (Exception ex)
        {
            GD.PushError($"[MainRoot] World startup failed: {ex}");
            NetworkManager.Instance?.Disconnect();
            CleanupActiveWorld();
            Input.MouseMode = Input.MouseModeEnum.Visible;
            if (GodotObject.IsInstanceValid(_menu))
                _menu.ShowConnectionError(ex.Message);
        }
        finally
        {
            _loadingSession = false;
        }
    }

    private void OnReturnToMenu()
    {
        NetworkManager.Instance?.Disconnect();
        CleanupActiveWorld();
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _menu.ShowMenu();
    }
}
