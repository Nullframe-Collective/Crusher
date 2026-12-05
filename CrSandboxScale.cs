using System.Collections;
using System.Reflection;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace Crusher;

internal static class CrSandboxScale
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
    private static bool _resolved;
    private static FieldInfo _instance;
    private static FieldInfo _scaled;
    private static FieldInfo _movement;
    private static FieldInfo _movementScale;

    internal static void Forget(PlayerNetworkController avatar)
    {
        if (!avatar || !Resolve())
        {
            return;
        }

        try
        {
            object world = _instance.GetValue(null);
            if (world == null)
            {
                return;
            }

            if (_scaled.GetValue(world) is IDictionary scaled)
            {
                scaled.Remove(avatar.Pointer);
            }

            if (_movement.GetValue(world) is Component movement && movement && movement.gameObject.Pointer == avatar.gameObject.Pointer)
            {
                _movementScale.SetValue(world, avatar.transform.localScale);
            }
        }
        catch (Exception exception)
        {
            MelonLogger.Warning("Crusher sandbox scale reset failed: " + exception.Message);
            _instance = null;
        }
    }

    private static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            Type world = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("NullServers.Sandbox.SandboxWorld", false))
                .FirstOrDefault(type => type != null);
            if (world != null)
            {
                _instance = world.GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static);
                _scaled = world.GetField("_scaled", Flags);
                _movement = world.GetField("_movement", Flags);
                _movementScale = world.GetField("_movementScale", Flags);
                if (_scaled == null || _movement == null || _movementScale == null)
                {
                    _instance = null;
                }
            }
        }

        return _instance != null;
    }
}
