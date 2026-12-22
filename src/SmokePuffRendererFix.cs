using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace ValPerfPatcher
{
    /// <summary>
    /// Base game 1.0.32, triggered by mod smoke. Smoke puffs used to be drawn by one shared SmokeRenderer; since 1.0.32
    /// each puff draws itself, and Smoke.Awake reads the material of its own MeshRenderer. A mod's puff made for the older
    /// game has none (Bestiary's SmokeBall1, spawned by its fire drake's attack), so Awake throws. Unity then switches the
    /// component off, so the puff is never moved, faded or removed: an invisible ball with physics stays until the area or
    /// the world is left, one more per puff (38 in a 2.5 h session).
    /// When a spawner appears, its puff prefab is checked once; one without a renderer or material gets the mesh and
    /// material of the game's own puff (taken from the campfire), which is how it looked before 1.0.32.
    /// </summary>
    internal static class SmokePuffRendererFix
    {
        private const string VanillaSource = "fire_pit";

        private static readonly HashSet<int> Checked = new HashSet<int>();
        private static ManualLogSource _log;

        public static string Apply(Harmony harmony, ManualLogSource log)
        {
            _log = log;
            var awake = AccessTools.DeclaredMethod(typeof(SmokeSpawner), "Awake", System.Type.EmptyTypes);
            if (awake == null || AccessTools.DeclaredField(typeof(Smoke), "m_mr")?.FieldType != typeof(MeshRenderer))
                return "the game's smoke code has changed since this fix was written";
            harmony.Patch(awake, postfix: new HarmonyMethod(typeof(SmokePuffRendererFix), nameof(Postfix)));
            return null;
        }

        private static void Postfix(SmokeSpawner __instance)
        {
            var puff = __instance.m_smokePrefab;
            if (puff == null || Checked.Contains(puff.GetInstanceID())) return;
            if (IsDrawable(puff) || puff.GetComponent<Smoke>() == null)
            {
                Checked.Add(puff.GetInstanceID());
                return;
            }

            var source = VanillaPuff();
            if (source == null) return; // no world loaded yet: look again at the next spawner
            Checked.Add(puff.GetInstanceID());

            var filter = puff.GetComponent<MeshFilter>();
            if (filter == null) filter = puff.AddComponent<MeshFilter>();
            var renderer = puff.GetComponent<MeshRenderer>();
            if (renderer == null) renderer = puff.AddComponent<MeshRenderer>();
            if (filter == null || renderer == null) return; // Unity refused (another kind of renderer is on it)

            var from = source.GetComponent<MeshRenderer>();
            if (filter.sharedMesh == null) filter.sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            renderer.sharedMaterials = from.sharedMaterials;
            renderer.shadowCastingMode = from.shadowCastingMode;
            renderer.receiveShadows = from.receiveShadows;
            renderer.lightProbeUsage = from.lightProbeUsage;
            renderer.reflectionProbeUsage = from.reflectionProbeUsage;
            _log.LogInfo($"Smoke puffs: '{puff.name}' (from '{__instance.transform.root.name}') was made for an older Valheim; gave it the game's own smoke look.");
        }

        private static bool IsDrawable(GameObject puff)
        {
            var renderer = puff.GetComponent<MeshRenderer>();
            return renderer != null && renderer.sharedMaterial != null;
        }

        private static GameObject VanillaPuff()
        {
            if (ZNetScene.instance == null) return null;
            var fire = ZNetScene.instance.GetPrefab(VanillaSource);
            var spawner = fire != null ? fire.GetComponentInChildren<SmokeSpawner>(true) : null;
            var puff = spawner != null ? spawner.m_smokePrefab : null;
            if (puff == null || !IsDrawable(puff)) return null;
            var filter = puff.GetComponent<MeshFilter>();
            return filter != null && filter.sharedMesh != null ? puff : null;
        }
    }
}
