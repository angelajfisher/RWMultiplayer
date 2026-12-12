using HarmonyLib;
using RimWorld;

namespace MultifactionCompat;

[HarmonyPatch(typeof(Quest), "Notify_SignalReceived")]
internal static class QuestSignalFactionPatch
{
	private static void Prefix(Quest __instance, ref QuestFactionScope __state)
	{
		if (QuestOwnership.Enabled)
		{
			__state = QuestOwnership.Enter(__instance);
		}
	}

	private static void Finalizer(QuestFactionScope __state)
	{
		__state?.Dispose();
	}
}
