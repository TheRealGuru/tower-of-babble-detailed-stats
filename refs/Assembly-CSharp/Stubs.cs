// Signatures only, so the plugin compiles without the game's files. Never shipped: the real game supplies these.
using System.Collections.Generic;
using UnityEngine;

namespace SticksAndStones.Data
{
    public class UnitDef { public string word, kind; }
}

namespace SticksAndStones.Game
{
    public class GameController : MonoBehaviour { }
}

namespace SticksAndStones.Meta
{
    public static class CommunalTalents { public static float BurnAuraPct { get { throw null; } } }
}

namespace SticksAndStones.Sim
{
    public class Building : MonoBehaviour
    {
        public int StatsId;
        public Data.UnitDef Base { get { throw null; } }
        public bool IsCivilian { get { throw null; } }
        public Dictionary<string, float> EffectiveSpecials() { throw null; }
        public float EffectiveDamage() { throw null; }
        public float SupportAuraMult() { throw null; }
    }

    public class Enemy : MonoBehaviour
    {
        public float Health { get { throw null; } }
        public float Overkill { get { throw null; } }
    }

    public class WaveManager : MonoBehaviour { }
    public static class WaveState { public static float CombatTime; public static bool Combat { get { throw null; } } }

    public static class Relics
    {
        public static bool Has(string id) { throw null; }
        public static float AuraMult() { throw null; }
        public static float BurnAuraRateMult() { throw null; }
        public static float HealAuraMult() { throw null; }
        public static float BurnMult() { throw null; }
    }

    public static class MatchStats
    {
        // The order matters: the numbers behind these names are compiled into the plugin.
        public enum Dmg { Direct, Chain, Splash, Burn, Poison, Thorns, Punish, Crit, Splinter }
    }
}
