namespace Multiplayer.Common.Networking.Packet;

[PacketDefinition(Packets.Client_PauseBarrier)]
public record struct ClientPauseBarrierPacket(int id, bool release) : IPacket
{
    public int id = id;
    public bool release = release;
    public void Bind(PacketBuffer buf) { buf.Bind(ref id); buf.Bind(ref release); }
}

[PacketDefinition(Packets.Server_PauseBarrier)]
public record struct ServerPauseBarrierPacket(int id, bool warning, string waiting) : IPacket
{
    public int id = id;
    public bool warning = warning;
    public string waiting = waiting;
    public void Bind(PacketBuffer buf) { buf.Bind(ref id); buf.Bind(ref warning); buf.Bind(ref waiting); }
}
