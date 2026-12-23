using System;
using MelonLoader;
using Il2CppPotatoPeeler;
using UnityEngine;
using Random = System.Random;

namespace PotatoDonation
{
    // 채소주문 (112개): 70% 채소상자(5분), 30% 대왕감자(2분). 실패하면 감자 추가.
    public static class VeggieOrder
    {
        static readonly Random Rng = new Random();
        static float T => Time.unscaledTime;
        static float _crateDeadline, _giantDeadline;
        static PotatoBoss _giant;

        public static void Order() { if (Rng.NextDouble() < 0.3) Giant(); else Crate(); }

        public static void Crate()
        {
            var ev = VegetableCrateEvent.Instance;
            var prefabs = ev?.cratePrefabs;
            if (prefabs == null || prefabs.Length == 0) { MelonLogger.Warning("Veg: no crate event"); return; }
            if (ev.IsRunning) { _crateDeadline += 300f; MelonLogger.Msg("VEG crate already running, +5 min"); return; }
            var prefab = prefabs[Rng.Next(prefabs.Length)];
            bool ok = ev.Spawn(prefab);
            if (ok) _crateDeadline = T + 300f;
            MelonLogger.Msg($"VEG crate spawn={ok} prefab={prefab?.name} total={ev.Crate?.Total}");
        }

        public static void Giant()
        {
            _giant = UnityEngine.Object.FindObjectOfType<PotatoBoss>(true);
            if (_giant == null) { MelonLogger.Msg("VEG giant: no PotatoBoss in scene, crate instead"); Crate(); return; }
            if (_giant.IsDefeated || _giant.IsSpawned) _giant.ResetToDormant();
            _giant.ForceSpawn();
            _giantDeadline = T + 120f;
            MelonLogger.Msg($"VEG giant spawned state={_giant.State} needPeeled={_giant.requiredPeeledCount}");
        }

        public static void Tick()
        {
            if (_crateDeadline > 0)
            {
                var ev = VegetableCrateEvent.Instance;
                if (ev == null || !ev.IsRunning) { _crateDeadline = 0; MelonLogger.Msg("VEG crate done!"); }
                else if (T >= _crateDeadline) { _crateDeadline = 0; ev.Clear(); Fail("crate"); }
            }
            if (_giantDeadline > 0)
            {
                if (_giant == null || _giant.IsDefeated) { _giantDeadline = 0; MelonLogger.Msg("VEG giant peeled!"); }
                else if (T >= _giantDeadline) { _giantDeadline = 0; _giant.ResetToDormant(); Fail("giant"); }
            }
        }

        static void Fail(string what)
        {
            bool door = Effects.DoorOpen();
            int n = (door ? Rng.Next(500, 1001) : Rng.Next(10, 51)) * Effects.Mult;
            Effects.AddPotatoes(n, $"veg {what} failed (door={door})");
        }
    }
}
