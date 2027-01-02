namespace VibeCast.Core;

// An advertisement from an already-paired remote is not a new pairing. Offer explicit repair instead of hiding it or silently deleting its bond.
public enum RemotePairingAction { Pair, Repair, Ignore }

public static class RemotePairing
{
    public static RemotePairingAction For(bool paired, bool connected) =>
        !paired ? RemotePairingAction.Pair : connected ? RemotePairingAction.Ignore : RemotePairingAction.Repair;

    public static bool Automatic(RemotePairingAction action, bool known, int signal) =>
        action == RemotePairingAction.Pair && known && signal > -75;
}
