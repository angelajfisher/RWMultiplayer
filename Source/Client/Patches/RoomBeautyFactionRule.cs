namespace Multiplayer.Client;

public static class RoomBeautyFactionRule
{
    public static T Select<T>(T mapOwner, T spectator, bool ownerIsPlayer) => ownerIsPlayer ? mapOwner : spectator;
}
