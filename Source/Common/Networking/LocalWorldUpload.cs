using System;
using System.Diagnostics;
using Multiplayer.Common.Networking.Packet;

namespace Multiplayer.Common;

// A hosted client's peer lives in the same process. Dispatch its already
// compressed immutable snapshot on the server queue, without depending on a
// rendering frame or fragmenting it into thousands of in-memory packets.
public static class LocalWorldUpload
{
    public static void Enqueue(MultiplayerServer server, ConnectionBase serverConnection, byte[] data, int generation)
    {
        if (data.Length > ConnectionBase.MaxFragmentPacketTotalSize - 6)
            throw new PacketSendException($"World upload too large: {data.Length} bytes");
        long queuedAt = Stopwatch.GetTimestamp();
        server.Enqueue(() =>
        {
            if (MultiplayerServer.instance != server || !server.worldData.CreatingJoinPoint ||
                server.worldData.JoinPointGeneration != generation ||
                serverConnection.StateObj is not ServerPlayingState state)
            {
                ServerLog.Log("Join point local upload discarded: server, connection or request no longer active.");
                return;
            }
            try
            {
                ServerLog.Log($"Join point local upload dispatched after {(Stopwatch.GetTimestamp() - queuedAt) * 1000.0 / Stopwatch.Frequency:F0} ms; bytes={data.Length}");
                state.HandleWorldDataUpload(new ByteReader(data));
            }
            catch (Exception e)
            {
                ServerLog.Error($"Join point local upload failed: {e}");
            }
        });
    }
}
