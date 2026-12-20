using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace Desynctegrator
{
    // Dubs reads Room.role directly, which can still be null after a snapshot reload.
    internal static class HygieneWanderRoomRolePatch
    {
        private static readonly FieldInfo RoleField = AccessTools.Field(typeof(Room), "role");
        private static readonly MethodInfo ReadRoleMethod = AccessTools.Method(typeof(HygieneWanderRoomRolePatch), nameof(ReadRole));

        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName("DubsBadHygiene.Patches.HarmonyPatches+Patch_CanWanderToCell");
            if (type == null)
            {
                if (AccessTools.TypeByName("DubsBadHygiene.DubsBadHygieneMod") != null)
                    Log.Error("[Desynctegrator] HYGIENE WANDER PATCH FAILED: Dubs wander hook not found.");
                return;
            }
            var method = AccessTools.DeclaredMethod(type, "Postfix");
            if (method == null || RoleField == null || ReadRoleMethod == null || AccessTools.PropertyGetter(typeof(Room), "Role") == null)
                throw new MissingMemberException("Dubs wander postfix or RimWorld room role");
            harmony.Patch(method, transpiler: new HarmonyMethod(typeof(HygieneWanderRoomRolePatch), nameof(Transpiler)) { priority = Priority.First });
            Log.Message("[Desynctegrator] Dubs Bad Hygiene wander checks refresh dirty room roles in multiplayer.");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = instructions.ToList();
            int found = codes.Count(code => code.opcode == OpCodes.Ldfld && Equals(code.operand, RoleField));
            if (found != 2)
                throw new InvalidOperationException("Expected two Dubs wander room role reads; found " + found);
            foreach (var code in codes)
                if (code.opcode == OpCodes.Ldfld && Equals(code.operand, RoleField))
                {
                    code.opcode = OpCodes.Call;
                    code.operand = ReadRoleMethod;
                }
            return codes;
        }

        private static RoomRoleDef ReadRole(Room room)
        {
            return MP.IsInMultiplayer ? room.Role : (RoomRoleDef)RoleField.GetValue(room);
        }
    }
}
