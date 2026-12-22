namespace EnemySyncRevamped.Client;

/// <summary>Gives the camera back to the hero after something took it.</summary>
internal static class HeroCamera {
    /// <summary>
    /// Some hazards (the sand worms of the Sands of Karak, the void tendrils of the Abyss) stop the
    /// camera while they drag the hero away, and the Swamp Barnacle makes it look up while it pulls the
    /// hero in. The game undoes it when it brings the hero back or the enemy lets go. Neither happens
    /// when the cocoon catches the hero, and then the camera stayed behind until the next room.
    /// </summary>
    public static void Release() {
        var game = GameManager.instance;
        var camera = game != null ? game.cameraCtrl : null;
        if (game == null || camera == null) return;
        var target = camera.camTarget;
        if (target != null) target.StopCamRising();
        // On the way out of the room the game itself stops the camera.
        if (camera.mode != CameraController.CameraMode.FROZEN || game.GameState == GlobalEnums.GameState.EXITING_LEVEL) return;
        // Unless a scene steers what the camera looks at: that is its own to end.
        camera.StopFreeze(stopFreezeTarget: target != null && !target.IsFreeModeManual);
    }
}
