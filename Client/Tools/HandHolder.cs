using UnityEngine;

namespace EnemySyncRevamped.Client;

/// <summary>The teammate who holds a tool in their hands, as seen here.</summary>
internal sealed class HandHolder {
    private readonly ushort _player;
    private readonly Transform _original;
    private Renderer? _hidden;

    /// <summary>The tool comes with its own picture of Hornet. The usual one is hidden meanwhile.</summary>
    public bool Replaced;

    public HandHolder(ushort player, Transform original) {
        _player = player;
        _original = original;
    }

    /// <summary>Every frame: the tool is where its player is, and faces the same way.</summary>
    public void Carry(Transform tool) {
        var player = Players.GetPlayerObject(_player);
        var picture = player != null ? player.GetComponent<MeshRenderer>() : null;
        if (_hidden != null && (!Replaced || _hidden != picture)) LetGo();
        if (player == null) {
            // Out of sight until the player is here again.
            tool.localScale = Vector3.zero;
            return;
        }
        if (Replaced && picture != null && picture.enabled) {
            picture.enabled = false;
            _hidden = picture;
        }
        var t = player.transform;
        tool.SetPositionAndRotation(t.TransformPoint(_original.localPosition), t.rotation * _original.localRotation);
        tool.localScale = Vector3.Scale(t.lossyScale, _original.localScale);
    }

    /// <summary>The player's usual picture is back.</summary>
    public void LetGo() {
        if (_hidden != null) _hidden.enabled = true;
        _hidden = null;
    }
}
