using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using SticksAndStones.Game;
using SticksAndStones.Meta;
using SticksAndStones.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Damage stats for Towers of Babble: hold Ctrl while pointing at a tower and its hover box says where its
/// damage came from in the last wave (or the current one), what crits added, and how much was overkill.
/// It also adds real numbers to the burn, heal and armour auras in that box.
///
/// It only listens. The game reports each hit to MatchStats right after applying it, so a hit is measured as the enemy
/// takes it (which gives the health it had left) and filed under the tower and kind the game then reports.
/// </summary>
[BepInPlugin("babblesolver.damagestats", "Damage Stats", "0.3.0")]
public class DamageStats : BaseUnityPlugin
{
    private enum Source { Main, Multishot, Pierce, Chain, Splash, Splinter, Overflow, Poison, PoisonBurst, Burn, Thorns, Punishment }
    private static readonly string[] SourceNames =
    {
        "main shot", "multishot", "pierce", "chain", "splash", "relics", "relics", "poison", "relics", "burn", "thorns", "relics"
    };
    private const int Sources = 12;

    /// <summary>One tower's wave. Useful damage is what came off an enemy's health; wasted is the overkill.</summary>
    private sealed class Stats
    {
        public readonly float[] Useful = new float[Sources], Wasted = new float[Sources];
        public int Shots, Crits;                // hits that could crit, and those that did
        public float CritExtra;                 // useful damage there wouldn't have been without the crit
        public float KillNeeded, KillDealt;     // over the killing hits: health left, and the damage of the hit
    }

    /// <summary>A burn or poison tick that may turn out to be the one that kills.</summary>
    private struct Tick { public Enemy Enemy; public int Id; public Source Source; public float Share; }

    /// <summary>What one tower added to an enemy's next burn tick.</summary>
    private struct BurnPart { public int Id; public float Amount; }

    private static readonly Dictionary<int, Stats> byTower = new Dictionary<int, Stats>();     // by the game's StatsId

    // ----- lifecycle -----

    private void Awake()
    {
        Harmony harmony = new Harmony("babblesolver.damagestats");
        bool all = Patch(harmony, typeof(Enemy), "TakeDamage", "BeforeHit", "AfterHit")
            & Patch(harmony, typeof(Enemy), "TakeTrueDamage", "BeforeHit", "AfterTrueHit")
            & Patch(harmony, typeof(Enemy), "Update", "BeforeEnemyUpdate", null)
            & Patch(harmony, typeof(Enemy), "ApplyDot", "BeforeDot", "AfterDot")
            & Patch(harmony, typeof(Enemy), "ApplyBurn", null, "AfterBurn")
            & Patch(harmony, typeof(Enemy), "DieFromDamage", "BeforeDeath", null)
            & Patch(harmony, typeof(GameController), "DeliverHit", "BeforeDeliver", "AfterDeliver")
            & Patch(harmony, typeof(MatchStats), "Damage", "OnDamage", null)
            & Patch(harmony, typeof(MatchStats), "Reset", "OnNewLevel", null)
            & Patch(harmony, typeof(WaveManager), "StartWave", "OnWaveStart", null)
            & Patch(harmony, typeof(Building), "DescribeStats", null, "AddToHoverBox")
            & Patch(harmony, typeof(Building), "SpecialRow", "BeforeSpecials", "AfterSpecials")
            & Patch(harmony, typeof(Building), "SpecialText", null, "AddAuraNumbers");
        Logger.LogInfo(all ? "Loaded. Hold Ctrl and point at a tower in a level." : "The game changed, so some numbers will be missing or wrong.");
    }

    private bool Patch(Harmony harmony, Type type, string method, string prefix, string postfix)
    {
        MethodInfo target = AccessTools.Method(type, method);
        if (target == null) { Logger.LogWarning("Missing in the game: " + type.Name + "." + method); return false; }
        harmony.Patch(target, Mine(prefix), Mine(postfix));
        return true;
    }

    private static HarmonyMethod Mine(string name) { return name == null ? null : new HarmonyMethod(AccessTools.Method(typeof(DamageStats), name)); }

    private static void OnNewLevel() { byTower.Clear(); ticks.Clear(); burning.Clear(); hitWaiting = false; }

    /// <summary>The last wave stays up until the next one really starts.</summary>
    private static void OnWaveStart() { if (!WaveState.Combat) { byTower.Clear(); burning.Clear(); } }

    // ----- hits: measured by the enemy, then claimed by the report that follows -----

    private static bool hitWaiting, hitCrit, critPartNext;
    private static float hitHealth, hitDamage;
    private static Source shotSource = Source.Pierce;       // direct hits outside DeliverHit are the pierce sweep

    private static void BeforeHit(Enemy __instance, ref float __state)
    {
        __state = Mathf.Max(0f, __instance.Health);
        DropTicks(__instance);
    }

    private static void AfterHit(float __result, float __state, bool crit) { SetHit(__result, __state, crit); }
    private static void AfterTrueHit(float __result, float __state) { SetHit(__result, __state, false); }

    private static void SetHit(float damage, float health, bool crit)
    {
        hitWaiting = true; critPartNext = false;
        hitDamage = damage; hitHealth = health; hitCrit = crit;
    }

    private static void BeforeDeliver(Enemy t, List<Enemy> volley, ref Source __state)
    {
        __state = shotSource;
        shotSource = volley != null && volley.Count > 0 && volley[0] != t ? Source.Multishot : Source.Main;
    }

    private static void AfterDeliver(Source __state) { shotSource = __state; }

    private static void OnDamage(int id, MatchStats.Dmg kind, float amount)
    {
        if (critPartNext)
        {
            critPartNext = false;
            if (kind == MatchStats.Dmg.Crit) return;        // the crit half of the hit just filed
        }
        if (hitWaiting) { hitWaiting = false; FileHit(id, kind, amount); }
        else if (kind == MatchStats.Dmg.Poison || kind == MatchStats.Dmg.Burn) FileTick(id, kind, amount);
    }

    private static void FileHit(int id, MatchStats.Dmg kind, float amount)
    {
        bool shot = kind == MatchStats.Dmg.Direct || kind == MatchStats.Dmg.Chain || kind == MatchStats.Dmg.Splash;
        critPartNext = shot && hitCrit;
        if (id == 0 || hitDamage <= 0f) return;
        Stats s = Of(id);
        int source = (int)SourceOf(kind);
        float useful = Mathf.Min(hitDamage, hitHealth);
        s.Useful[source] += useful;
        s.Wasted[source] += hitDamage - useful;
        if (shot)
        {
            s.Shots++;
            // The game reports a crit as its normal damage first, so anything useful beyond that is thanks to the crit.
            if (hitCrit) { s.Crits++; s.CritExtra += Mathf.Max(0f, useful - amount); }
        }
        if (hitHealth > 0f && hitDamage >= hitHealth) { s.KillNeeded += hitHealth; s.KillDealt += hitDamage; }
    }

    private static Source SourceOf(MatchStats.Dmg kind)
    {
        switch (kind)
        {
            case MatchStats.Dmg.Chain: return Source.Chain;
            case MatchStats.Dmg.Splash: return Source.Splash;
            case MatchStats.Dmg.Splinter: return Source.Splinter;
            case MatchStats.Dmg.Crit: return Source.Overflow;
            case MatchStats.Dmg.Poison: return Source.PoisonBurst;
            case MatchStats.Dmg.Burn: return Source.Burn;
            case MatchStats.Dmg.Thorns: return Source.Thorns;
            case MatchStats.Dmg.Punish: return Source.Punishment;
            default: return shotSource;
        }
    }

    // ----- burn and poison: reported without the overkill, which only shows once the enemy dies -----

    private static Enemy ticking;
    private static readonly List<Tick> ticks = new List<Tick>();

    private static void BeforeEnemyUpdate(Enemy __instance)
    {
        ticking = __instance;
        hitWaiting = critPartNext = false;
        if (ticks.Count > 0) ticks.Clear();
    }

    private static void BeforeDot(Enemy __instance, ref Enemy __state) { __state = ticking; ticking = __instance; hitWaiting = critPartNext = false; }
    private static void AfterDot(Enemy __instance, Enemy __state) { DropTicks(__instance); ticking = __state; }

    private static void DropTicks(Enemy enemy)
    {
        for (int i = ticks.Count - 1; i >= 0; i--) if (ticks[i].Enemy == enemy) ticks.RemoveAt(i);
    }

    /// <summary>Overlapping burn auras fill one pool per enemy, and the game credits each tick to the strongest. This remembers who added what.</summary>
    private static readonly Dictionary<Enemy, List<BurnPart>> burning = new Dictionary<Enemy, List<BurnPart>>();

    private static void AfterBurn(Enemy __instance, float dmg, Building source, float ____burnAccum)
    {
        if (dmg <= 0f || source == null || source.StatsId == 0 || ____burnAccum <= 0f) return;      // nothing added if the enemy is immune
        List<BurnPart> parts;
        if (!burning.TryGetValue(__instance, out parts)) burning[__instance] = parts = new List<BurnPart>();
        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i].Id != source.StatsId) continue;
            parts[i] = new BurnPart { Id = source.StatsId, Amount = parts[i].Amount + dmg };
            return;
        }
        parts.Add(new BurnPart { Id = source.StatsId, Amount = dmg });
    }

    private static void FileTick(int id, MatchStats.Dmg kind, float amount)
    {
        Source source = kind == MatchStats.Dmg.Burn ? Source.Burn : Source.Poison;
        if (ticks.Count > 0 && ticks[ticks.Count - 1].Enemy == ticking && ticks[ticks.Count - 1].Source != source) DropTicks(ticking);
        List<BurnPart> parts;
        if (source == Source.Burn && ticking != null && burning.TryGetValue(ticking, out parts) && parts.Count > 0)
        {
            float total = 0f;
            foreach (BurnPart p in parts) total += p.Amount;
            foreach (BurnPart p in parts) AddTick(p.Id, source, amount * p.Amount / total);
            parts.Clear();
        }
        else AddTick(id, source, amount);
    }

    private static void AddTick(int id, Source source, float amount)
    {
        if (id == 0 || amount <= 0f) return;
        Of(id).Useful[(int)source] += amount;
        float health = ticking == null ? 0f : ticking.Health;       // not yet reduced by this tick
        if (health > 0f) ticks.Add(new Tick { Enemy = ticking, Id = id, Source = source, Share = amount / health });
    }

    private static void BeforeDeath(Enemy __instance)
    {
        for (int i = 0; i < ticks.Count; i++)
        {
            if (ticks[i].Enemy != __instance) continue;
            Of(ticks[i].Id).Wasted[(int)ticks[i].Source] += __instance.Overkill * ticks[i].Share;
        }
        DropTicks(__instance);
        burning.Remove(__instance);
    }

    private static Stats Of(int id)
    {
        Stats s;
        if (!byTower.TryGetValue(id, out s)) byTower[id] = s = new Stats();
        return s;
    }

    private static float Sum(float[] values) { float t = 0f; foreach (float v in values) t += v; return t; }

    // ----- the tower's hover box -----

    /// <summary>While Ctrl is held, the box says how the last wave went instead of what the word means.</summary>
    private static void AddToHoverBox(Building __instance, List<string> __result)
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.ctrlKey.isPressed || __result == null || __instance.IsCivilian || __instance.Base == null) return;
        Stats s;
        bool has = byTower.TryGetValue(__instance.StatsId, out s);
        if (!has && __instance.Base.kind != "TOWER") return;

        int definition = __result.IndexOf(Grey("DEFINITION"));
        if (definition >= 0) __result.RemoveRange(definition, __result.Count - definition);
        __result.Add(Grey(WaveState.Combat ? "THIS WAVE" : "LAST WAVE"));
        float useful = has ? Sum(s.Useful) : 0f, wasted = has ? Sum(s.Wasted) : 0f, all = 0f;
        if (useful + wasted <= 0f) { __result.Add("no damage"); return; }
        foreach (Stats one in byTower.Values) all += Sum(one.Useful);

        __result.Add(Row("DAMAGE", useful.ToString("N0") + " (" + Percent(useful, all) + " of all towers)"));
        __result.Add(Row("FROM", Breakdown(s, useful)));
        if (s.Crits > 0) __result.Add(Row("CRITS", Percent(s.Crits, s.Shots) + " of hits, adding " + Percent(s.CritExtra, useful) + " of the damage"));
        __result.Add(Row("OVERKILL", Percent(wasted, useful + wasted) + " wasted" + (s.KillNeeded > 0f ? ", killing hits do " + (s.KillDealt / s.KillNeeded).ToString("0.0") + "x what's needed" : "")));
    }

    /// <summary>Like "88% splash, 7% main shot, 5% multishot", biggest first, leaving out anything under 1%.</summary>
    private static string Breakdown(Stats s, float useful)
    {
        Dictionary<string, float> parts = new Dictionary<string, float>();
        for (int i = 0; i < Sources; i++)
        {
            float before;
            parts.TryGetValue(SourceNames[i], out before);
            parts[SourceNames[i]] = before + s.Useful[i];
        }
        List<string> names = new List<string>(parts.Keys);
        names.Sort((a, b) => parts[b].CompareTo(parts[a]));
        List<string> shown = new List<string>();
        foreach (string name in names) if (parts[name] >= useful * 0.01f && parts[name] > 0f) shown.Add(Percent(parts[name], useful) + " " + name);
        return string.Join(", ", shown.ToArray());
    }

    // ----- aura numbers: the same sums the game does every frame -----

    private static Building describing;         // null when the text is for a word that isn't built

    private static void BeforeSpecials(Building __instance) { describing = __instance; }
    private static void AfterSpecials() { describing = null; }

    private static void AddAuraNumbers(string name, float v, ref string __result)
    {
        Building b = describing;
        if (name == "burn_aura") __result += " (" + BurnPerSecond(b, v).ToString("0.#") + " DPS)";
        else if (name == "heal_aura") __result += " (" + (5f * v / 12f * Relics.AuraMult() * Relics.HealAuraMult() * Support(b)).ToString("0.#") + " HPS)";
        else if (name == "armor_buff_aura") __result += " (+" + (2f * v / 12f * Relics.AuraMult() * Support(b)).ToString("0.#") + " armor)";
    }

    private static float Support(Building b) { return b == null ? 1f : b.SupportAuraMult(); }

    private static float BurnPerSecond(Building b, float v)
    {
        float slow;
        if (b != null && Relics.Has("flashpoint") && b.EffectiveSpecials().TryGetValue("slow_aura", out slow)) v += 0.4f * slow;
        float dps = 7.56f * v / 12f * Relics.AuraMult() * Relics.BurnAuraRateMult() * (1f + CommunalTalents.BurnAuraPct) * Relics.BurnMult();
        if (b != null && Relics.Has("superburn")) dps *= 1f + 2f * Mathf.Clamp01(b.EffectiveDamage() / 200f);
        // Ticking grows during a wave and starts over with the next one.
        if (!WaveState.Combat && Relics.Has("ticking")) dps /= 1f + Mathf.Clamp01(WaveState.CombatTime / 60f);
        return dps;
    }

    private static string Grey(string s) { return "<color=#999>" + s + "</color>"; }       // the game's own style
    private static string Row(string label, string value) { return Grey(label + ":") + " " + value; }

    private static string Percent(float part, float whole)
    {
        float p = whole > 0f ? part / whole * 100f : 0f;
        return p > 0f && p < 1f ? "<1%" : p.ToString("0") + "%";
    }
}
