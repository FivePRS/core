using CitizenFX.FiveM.Client;

namespace FivePRS.Client
{
    public static class NuiFocus
    {
        public static void Take()
        {
            Native.SetNuiFocus(false, false);
            Native.SetNuiFocus(true, true);
        }

        public static void Release() => Native.SetNuiFocus(false, false);

        public static void EnsureTaken()
        {
            if (!Native.IsNuiFocused())
                Take();
        }
    }
}
