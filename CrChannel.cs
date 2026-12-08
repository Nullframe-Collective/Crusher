using System.Buffers.Binary;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using MelonLoader;
using HarmonyLib;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Managing;
using Il2CppFishNet.Managing.Client;
using Il2CppFishNet.Managing.Server;
using Il2CppFishNet.Object;
using Il2CppFishNet.Serializing;
using Il2CppFishNet.Transporting;

namespace Crusher;

internal static class CrChannel
{
    internal const ushort BroadcastId = 0x4352;
    internal const int MaxBytes = 65536;

    private static readonly JsonSerializerOptions Json = new()
    {
        IncludeFields = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new CompactFloat() }
    };

    private static bool _warned;
    private static NetworkManager _registered;

    internal static event Action<int, CrMessage> ReceivedByHost;
    internal static event Action<CrMessage> ReceivedByClient;

    internal static bool Active { get; set; }

    internal static void Register(NetworkManager manager)
    {
        if (!manager || _registered == manager)
        {
            return;
        }

        Unregister();
        var handlers = manager.ServerManager?._broadcastHandlers;
        if (handlers != null && !handlers.ContainsKey(BroadcastId))
        {
            handlers.Add(BroadcastId, null);
        }

        _registered = manager;
    }

    internal static void Unregister()
    {
        if (_registered && _registered.ServerManager?._broadcastHandlers is { } handlers
            && handlers.ContainsKey(BroadcastId) && handlers[BroadcastId] == null)
        {
            handlers.Remove(BroadcastId);
        }

        _registered = null;
    }

    internal static void ToHost(NetworkManager manager, CrMessage message)
    {
        if (!manager)
        {
            return;
        }

        if (manager.ServerManager.Started)
        {
            ReceivedByHost?.Invoke(GameAccess.LocalId, message);
        }
        else if (manager.ClientManager.Started)
        {
            Send(manager, message, null, toServer: true);
        }
    }

    internal static void ToClient(NetworkManager manager, CrMessage message, int clientId)
    {
        if (!manager || !manager.ServerManager.Started)
        {
            return;
        }

        if (clientId == GameAccess.LocalId)
        {
            ReceivedByClient?.Invoke(message);
            return;
        }

        if (manager.ServerManager.Clients.TryGetValue(clientId, out NetworkConnection target) && target != null && target.IsAuthenticated)
        {
            Send(manager, message, new List<NetworkConnection> { target }, toServer: false);
        }
    }

    internal static void ToAll(NetworkManager manager, CrMessage message)
    {
        if (!manager || !manager.ServerManager.Started)
        {
            return;
        }

        int local = GameAccess.LocalId;
        var targets = new List<NetworkConnection>();
        foreach (NetworkConnection client in manager.ServerManager.Clients.Values)
        {
            if (client.IsAuthenticated && client.ClientId != local)
            {
                targets.Add(client);
            }
        }

        if (targets.Count > 0)
        {
            Send(manager, message, targets, toServer: false);
        }

        ReceivedByClient?.Invoke(message);
    }

    // The message is serialized once and the same packet goes to every target; a snapshot used to be re-encoded
    // for each client, many times a second while the crusher was being hit.
    private static void Send(NetworkManager manager, CrMessage message, List<NetworkConnection> targets, bool toServer)
    {
        string json = JsonSerializer.Serialize(message, Json);
        int size = Encoding.UTF8.GetByteCount(json);
        if (size > MaxBytes)
        {
            if (!_warned)
            {
                _warned = true;
                MelonLogger.Warning("Crusher message too large to send: " + size + " bytes (" + message.Kind + ")");
            }

            return;
        }

        PooledWriter body = WriterPool.Retrieve();
        PooledWriter writer = WriterPool.Retrieve();
        try
        {
            Write(body, writer, json);
            int padding = SplitPadding(manager, writer.Length);
            if (padding > 0 && size + padding <= MaxBytes)
            {
                writer.Store();
                body.Store();
                body = WriterPool.Retrieve();
                writer = WriterPool.Retrieve();
                Write(body, writer, json + new string(' ', padding));
            }

            if (toServer)
            {
                manager.TransportManager.SendToServer((byte)Channel.Reliable, writer.GetArraySegment(), DataOrderType.Default);
            }
            else
            {
                foreach (NetworkConnection target in targets)
                {
                    manager.TransportManager.SendToClient((byte)Channel.Reliable, writer.GetArraySegment(), target, DataOrderType.Default);
                }
            }
        }
        finally
        {
            writer.Store();
            body.Store();
        }
    }

    private static void Write(PooledWriter body, PooledWriter writer, string json)
    {
        body.WriteString(json);
        writer.WritePacketIdUnpacked(PacketId.Broadcast);
        writer.WriteUInt16(BroadcastId);
        writer.WriteInt32(body.Length);
        writer.WriteArraySegment(body.GetArraySegment());
    }

    // Same workaround NullServers applies to its own packets: a reliable message a few bytes under the split size
    // is sent unsplit and does not fit the relay once headers are added, which stalls the reliable channel for
    // that player. Padding it past the split size makes FishNet split it.
    private static int SplitPadding(NetworkManager manager, int length)
    {
        int split = 1200;
        try
        {
            var sizes = manager.TransportManager._lowestMtus;
            if (sizes != null && (int)Channel.Reliable < sizes.Length && sizes[(int)Channel.Reliable] > 0)
            {
                split = Math.Min(sizes[(int)Channel.Reliable], 65536);
            }
        }
        catch (Il2CppInterop.Runtime.Il2CppException)
        {
        }

        int safe = Math.Clamp(split, 512, 1200) - 8;
        return safe > 0 && split >= safe && length > safe && length <= split ? split + 1 - length : 0;
    }

    internal static bool Read(PooledReader reader, out CrMessage message)
    {
        message = null;
        var buffer = reader?._buffer;
        if (buffer == null || reader.Position < 0 || reader.Remaining < 2 || reader.Position > buffer.Length - reader.Remaining)
        {
            return false;
        }

        int position = reader.Position;
        ReadOnlySpan<byte> data = buffer.AsSpan().Slice(position, reader.Remaining);
        if (BinaryPrimitives.ReadUInt16LittleEndian(data) != BroadcastId)
        {
            return false;
        }

        int consumed = CrFrame.Parse(data, BroadcastId, MaxBytes, out string json);
        if (consumed <= 0)
        {
            reader.Skip(Math.Max(0, reader.Remaining));
            return true;
        }

        reader.Position = position + consumed;
        try
        {
            message = JsonSerializer.Deserialize<CrMessage>(json, Json);
        }
        catch (JsonException)
        {
            message = null;
        }

        return true;
    }

    private sealed class CompactFloat : JsonConverter<float>
    {
        public override float Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetSingle();

        public override void Write(Utf8JsonWriter writer, float value, JsonSerializerOptions options)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                writer.WriteNumberValue(0);
                return;
            }

            writer.WriteNumberValue(Math.Round((double)value, 3));
        }
    }

    [HarmonyPatch(typeof(ServerManager), nameof(ServerManager.ParseBroadcast))]
    private static class ServerPatch
    {
        private static bool Prefix(PooledReader reader, NetworkConnection conn, Channel channel)
        {
            if (!Read(reader, out CrMessage message))
            {
                return true;
            }

            if (Active && message != null && channel == Channel.Reliable && conn != null && conn.IsAuthenticated)
            {
                ReceivedByHost?.Invoke(conn.ClientId, message);
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(ClientManager), nameof(ClientManager.ParseBroadcast))]
    private static class ClientPatch
    {
        private static bool Prefix(PooledReader reader, Channel channel)
        {
            if (!Read(reader, out CrMessage message))
            {
                return true;
            }

            if (Active && message != null && channel == Channel.Reliable)
            {
                ReceivedByClient?.Invoke(message);
            }

            return false;
        }
    }
}
