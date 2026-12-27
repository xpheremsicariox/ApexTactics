// Minimal clean-room compile-time reference surface for ApexTactics.
// Signatures only: no LSPDFR code or binary is copied, tracked, or shipped.
// The real LSPD First Response assembly is supplied by the user's LSPDFR install.
using Rage;

namespace LSPD_First_Response.Mod.API
{
    public abstract class Plugin
    {
        public abstract void Initialize();
        public virtual void InitializeAgain() { }
        public abstract void Finally();
    }

    public sealed class LHandle
    {
        internal LHandle() { }
    }

    public static class Functions
    {
        public delegate void OnDutyStateChangedEventHandler(bool onDuty);
        public static event OnDutyStateChangedEventHandler OnOnDutyStateChanged
        {
            add { }
            remove { }
        }

        public static LHandle GetActivePursuit() => null;
        public static bool IsPursuitStillRunning(LHandle pursuit) => false;
        public static Ped[] GetPursuitCops(LHandle pursuit) => new Ped[0];
        public static Ped[] GetPursuitPeds(LHandle pursuit) => new Ped[0];
        public static bool IsPedArrested(Ped ped) => false;
    }
}
