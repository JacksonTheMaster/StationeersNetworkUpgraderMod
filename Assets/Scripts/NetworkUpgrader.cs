using Assets.Scripts.Networking;
using Assets.Scripts.Util;
using HarmonyLib;
using StationeersMods.Interface;
using System.Linq;
using UnityEngine;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Electrical;
using System.Collections.Generic;
using Assets.Scripts;
using Util.Commands;

[StationeersMod("NetworkUpgraderMod", "NetworkUpgraderMod", "1.0.0")]
public class NetworkUpgraderMod : ModBehaviour
{
    public override void OnLoaded(ContentHandler contentHandler)
    {
        Debug.Log("[NetworkUpgraderMod] v1.0.0 loaded");

        // Register the console command
        CommandLine.AddCommand("upgrade", new BasicCommand(
            UpgradeCommand.Execute,
            "Upgrades consecutive straight pipes/cables/chutes to long variants (3/5/10 segments)",
            new[] { "pipes", "cables", "chutes", "all" },
            false
        ));

        Debug.Log("[NetworkUpgraderMod] Console command 'upgrade' registered. Usage: upgrade <pipes|cables|chutes|all>");
    }
}

// ────────────────────────────────────────────────────────────────────────────────
// Console Command Handler
// ────────────────────────────────────────────────────────────────────────────────
public static class UpgradeCommand
{
    public static string Execute(string[] args)
    {
        // args[0] is the first argument after "upgrade" (the command name is not included)
        if (args == null || args.Length < 1)
        {
            return "Usage: upgrade <pipes|cables|chutes|all>";
        }

        var target = args[0].ToLower();

        bool upgradePipes = target == "pipes" || target == "all";
        bool upgradeCables = target == "cables" || target == "all";
        bool upgradeChutes = target == "chutes" || target == "all";

        if (!upgradePipes && !upgradeCables && !upgradeChutes)
        {
            return $"Unknown target '{args[0]}'. Use: pipes, cables, chutes, or all";
        }

        Debug.Log($"[NetworkUpgraderMod] Upgrading: Pipes={upgradePipes}, Cables={upgradeCables}, Chutes={upgradeChutes}");

        var result = ChainReplacer.ReplaceChains(upgradePipes, upgradeCables, upgradeChutes);

        var message = $"Upgraded {result.replaced} segments into {result.created} long variants";
        Debug.Log($"[NetworkUpgraderMod] {message}");

        return message;
    }
}

// ────────────────────────────────────────────────────────────────────────────────
// Chain Replacement for Pipes/Cables/Chutes
// ────────────────────────────────────────────────────────────────────────────────
public static class ChainReplacer
{
    // Mapping of base prefab names to their long variant names (10, 5, 3 segment versions)
    private static readonly Dictionary<string, string[]> LongVariants = new Dictionary<string, string[]>
    {
        // Pipes
        { "StructurePipeLiquidStraight", new[] { "StructurePipeLiquidStraight10", "StructurePipeLiquidStraight5", "StructurePipeLiquidStraight3" } },
        { "StructurePipeStraight", new[] { "StructurePipeStraight10", "StructurePipeStraight5", "StructurePipeStraight3" } },
        { "StructureInsulatedPipeStraight", new[] { "StructureInsulatedPipeStraight10", "StructureInsulatedPipeStraight5", "StructureInsulatedPipeStraight3" } },
        { "StructureInsulatedPipeLiquidStraight", new[] { "StructureInsulatedPipeLiquidStraight10", "StructureInsulatedPipeLiquidStraight5", "StructureInsulatedPipeLiquidStraight3" } },
        // Chutes
        { "StructureChuteStraight", new[] { "StructureChuteStraight10", "StructureChuteStraight5", "StructureChuteStraight3" } },
        // Cables
        { "StructureCableSuperHeavyStraight", new[] { "StructureCableSuperHeavyStraight10", "StructureCableSuperHeavyStraight5", "StructureCableSuperHeavyStraight3" } },
    };

    // Segment counts for long variants (10, 5, 3)
    private static readonly int[] VariantSegments = { 10, 5, 3 };

    public static (int replaced, int created) ReplaceChains(bool upgradePipes, bool upgradeCables, bool upgradeChutes)
    {
        Debug.Log("[ChainReplacer] Starting chain replacement...");

        var pipeObjects = new List<SmallGrid>();
        var cableObjects = new List<SmallGrid>();
        var chuteObjects = new List<SmallGrid>();

        // Get all objects
        foreach (var kvp in Referencable.Referencables)
        {
            var thing = kvp.Value as Thing;
            if (thing == null || thing.IsBeingDestroyed) continue;

            var smallGrid = thing as SmallGrid;
            if (smallGrid == null) continue;

            if (upgradePipes && smallGrid is Piping)
            {
                pipeObjects.Add(smallGrid);
            }
            else if (upgradeCables && smallGrid is Cable)
            {
                cableObjects.Add(smallGrid);
            }
            else if (upgradeChutes && smallGrid is Chute)
            {
                chuteObjects.Add(smallGrid);
            }
        }

        Debug.Log($"[ChainReplacer] Found {pipeObjects.Count} pipes, {cableObjects.Count} cables, {chuteObjects.Count} chutes");

        var chains = new List<List<SmallGrid>>();

        // Find chains for pipes
        if (upgradePipes)
        {
            var processed = new HashSet<SmallGrid>();
            foreach (var obj in pipeObjects)
            {
                if (processed.Contains(obj)) continue;
                var chain = ChainDetector.FindChain(obj, pipeObjects, processed);
                if (chain.Count >= 3) chains.Add(chain);
            }
        }

        // Find chains for cables
        if (upgradeCables)
        {
            var processed = new HashSet<SmallGrid>();
            foreach (var obj in cableObjects)
            {
                if (processed.Contains(obj)) continue;
                var chain = ChainDetector.FindChain(obj, cableObjects, processed);
                if (chain.Count >= 3) chains.Add(chain);
            }
        }

        // Find chains for chutes
        if (upgradeChutes)
        {
            var processed = new HashSet<SmallGrid>();
            foreach (var obj in chuteObjects)
            {
                if (processed.Contains(obj)) continue;
                var chain = ChainDetector.FindChain(obj, chuteObjects, processed);
                if (chain.Count >= 3) chains.Add(chain);
            }
        }

        Debug.Log($"[ChainReplacer] Found {chains.Count} chains to replace");

        int totalReplaced = 0;
        int totalCreated = 0;

        // Replace chains
        foreach (var chain in chains)
        {
            var result = TryReplaceChain(chain);
            totalReplaced += result.replaced;
            totalCreated += result.created;
        }

        Debug.Log($"[ChainReplacer] Chain replacement complete: {totalReplaced} segments replaced with {totalCreated} long variants");
        return (totalReplaced, totalCreated);
    }

    private static (int replaced, int created) TryReplaceChain(List<SmallGrid> chain)


    {
        var prefabName = chain[0].PrefabName ?? "Unknown";
        var typeName = chain[0].GetType().Name;

        Debug.Log($"[ChainReplacer] Replacing {typeName} chain of {chain.Count} segments (prefab: {prefabName})");

        // Check if we have long variants for this prefab
        if (!LongVariants.ContainsKey(prefabName))
        {
            Debug.Log($"[ChainReplacer] No long variants defined for {prefabName}");
            return (0, 0);
        }

        var variantNames = LongVariants[prefabName];

        // Determine the type for replacement
        if (chain[0] is Piping)
        {
            return ReplacePipeChainWithLongVariants(chain, variantNames);
        }
        else if (chain[0] is Chute)
        {
            return ReplaceChuteChainWithLongVariants(chain, variantNames);
        }
        else if (chain[0] is Cable)
        {
            return ReplaceCableChainWithLongVariants(chain, variantNames);
        }
        else
        {
            Debug.Log($"[ChainReplacer] Replacement not implemented for {typeName}");
            return (0, 0);
        }
    }

    private static (int replaced, int created) ReplacePipeChainWithLongVariants(List<SmallGrid> chain, string[] variantNames)
    {
        var remainingSegments = chain.Count;
        var currentIndex = 0;
        var direction = chain[0].ThingTransform.forward;
        var rotation = Quaternion.LookRotation(direction);
        int created = 0;

        // Get the color from the first segment to preserve it
        int colorIndex = -1;
        if (chain[0] is Piping firstPipe)
        {
            colorIndex = firstPipe.CustomColor?.Index ?? -1;
        }

        // Greedy algorithm: use largest possible variants first
        for (int i = 0; i < VariantSegments.Length && remainingSegments > 0; i++)
        {
            var segmentCount = VariantSegments[i];
            var variantName = variantNames[i];

            while (remainingSegments >= segmentCount)
            {
                var startPos = chain[currentIndex].Position;

                // Get the segments to replace
                var segmentsToReplace = chain.Skip(currentIndex).Take(segmentCount).ToList();

                // Remove old segments from networks and destroy them
                foreach (var segment in segmentsToReplace)
                {
                    var piping = (Piping)segment;
                    var pipeNetwork = piping.PipeNetwork;
                    if (pipeNetwork != null)
                    {
                        pipeNetwork.Remove(piping);
                    }
                    OnServer.Destroy(segment);
                }

                // Create the new long variant
                var newPipe = OnServer.Create<Piping>(variantName, startPos, rotation);
                if (newPipe != null)
                {
                    created++;

                    // Apply color if the original had one
                    if (colorIndex >= 0)
                    {
                        OnServer.SetCustomColor(newPipe, colorIndex);
                    }
                }
                else
                {
                    Debug.LogError($"[ChainReplacer] Failed to create {variantName}");
                }

                remainingSegments -= segmentCount;
                currentIndex += segmentCount;
            }
        }

        return (chain.Count - remainingSegments, created);
    }

    private static (int replaced, int created) ReplaceChuteChainWithLongVariants(List<SmallGrid> chain, string[] variantNames)
    {
        var remainingSegments = chain.Count;
        var currentIndex = 0;

        // For chutes, use the original rotation directly
        var rotation = chain[0].ThingTransform.rotation;
        int created = 0;

        // Get the color from the first segment to preserve it
        int colorIndex = chain[0].CustomColor?.Index ?? -1;

        // Greedy algorithm: use largest possible variants first
        for (int i = 0; i < VariantSegments.Length && remainingSegments > 0; i++)
        {
            var segmentCount = VariantSegments[i];
            var variantName = variantNames[i];

            while (remainingSegments >= segmentCount)
            {
                // For chutes, the pivot is at the far end
                var endPos = chain[currentIndex + segmentCount - 1].Position;

                // Get the segments to replace
                var segmentsToReplace = chain.Skip(currentIndex).Take(segmentCount).ToList();

                // Remove old segments from networks and destroy them
                foreach (var segment in segmentsToReplace)
                {
                    var chute = (Chute)segment;
                    try
                    {
                        var chuteNetwork = chute.ChuteNetwork;
                        if (chuteNetwork != null)
                        {
                            chuteNetwork.Remove(chute);
                        }
                    }
                    catch (System.Exception ex)
                    {
                        Debug.LogWarning($"[ChainReplacer] Error removing chute from network: {ex.Message}");
                    }
                    OnServer.Destroy(segment);
                }

                // Create the new long variant
                var newChute = OnServer.Create<Chute>(variantName, endPos, rotation);
                if (newChute != null)
                {
                    created++;

                    // Apply color if the original had one
                    if (colorIndex >= 0)
                    {
                        OnServer.SetCustomColor(newChute, colorIndex);
                    }
                }
                else
                {
                    Debug.LogError($"[ChainReplacer] Failed to create {variantName}");
                }

                remainingSegments -= segmentCount;
                currentIndex += segmentCount;
            }
        }

        return (chain.Count - remainingSegments, created);
    }

    private static (int replaced, int created) ReplaceCableChainWithLongVariants(List<SmallGrid> chain, string[] variantNames)
    {
        var remainingSegments = chain.Count;
        var currentIndex = 0;
        var direction = chain[0].ThingTransform.forward;
        var rotation = Quaternion.LookRotation(direction);
        int created = 0;

        // Get the color from the first segment to preserve it
        int colorIndex = chain[0].CustomColor?.Index ?? -1;

        // Greedy algorithm: use largest possible variants first
        for (int i = 0; i < VariantSegments.Length && remainingSegments > 0; i++)
        {
            var segmentCount = VariantSegments[i];
            var variantName = variantNames[i];

            while (remainingSegments >= segmentCount)
            {
                // For cables, the pivot is at the far end
                var endPos = chain[currentIndex + segmentCount - 1].Position;

                // Get the segments to replace
                var segmentsToReplace = chain.Skip(currentIndex).Take(segmentCount).ToList();

                // Remove old segments from networks and destroy them
                foreach (var segment in segmentsToReplace)
                {
                    var cable = (Cable)segment;
                    var cableNetwork = cable.CableNetwork;
                    if (cableNetwork != null)
                    {
                        cableNetwork.Remove(cable);
                    }
                    OnServer.Destroy(segment);
                }

                // Create the new long variant at the calculated position
                var newCable = OnServer.Create<Cable>(variantName, endPos, rotation);
                if (newCable != null)
                {
                    created++;

                    // Apply color if the original had one
                    if (colorIndex >= 0)
                    {
                        OnServer.SetCustomColor(newCable, colorIndex);
                    }
                }
                else
                {
                    Debug.LogError($"[ChainReplacer] Failed to create {variantName}");
                }

                remainingSegments -= segmentCount;
                currentIndex += segmentCount;
            }
        }

        return (chain.Count - remainingSegments, created);
    }
}

// ────────────────────────────────────────────────────────────────────────────────
// Chain Detection for Pipes/Cables/Chutes
// ────────────────────────────────────────────────────────────────────────────────
public static class ChainDetector
{
    public static List<SmallGrid> FindChain(SmallGrid start, List<SmallGrid> candidates, HashSet<SmallGrid> processed)
    {
        var chain = new List<SmallGrid> { start };
        processed.Add(start);

        // For chutes, chain extends along the 'right' axis, not forward
        bool isChute = start is Chute;

        Vector3 direction;
        if (isChute)
        {
            direction = start.ThingTransform.right;
        }
        else
        {
            direction = start.ThingTransform.forward;
        }

        var currentPos = start.Position;

        // Search forward
        while (true)
        {
            var nextPos = currentPos + direction * 0.5f; // SmallGrid spacing
            var nextObj = FindAtPosition(nextPos, candidates, start.PrefabHash);

            if (nextObj == null || processed.Contains(nextObj) ||
                !IsSameOrientation(start, nextObj, isChute) || !IsSameType(start, nextObj))
            {
                break;
            }

            chain.Add(nextObj);
            processed.Add(nextObj);
            currentPos = nextPos;
        }

        // Search backward
        currentPos = start.Position;
        while (true)
        {
            var prevPos = currentPos - direction * 0.5f;
            var prevObj = FindAtPosition(prevPos, candidates, start.PrefabHash);

            if (prevObj == null || processed.Contains(prevObj) ||
                !IsSameOrientation(start, prevObj, isChute) || !IsSameType(start, prevObj))
            {
                break;
            }

            chain.Insert(0, prevObj); // Add to beginning
            processed.Add(prevObj);
            currentPos = prevPos;
        }

        return chain;
    }

    private static SmallGrid FindAtPosition(Vector3 position, List<SmallGrid> candidates, int prefabHash)
    {
        foreach (var candidate in candidates)
        {
            if (candidate.PrefabHash == prefabHash &&
                Vector3.Distance(candidate.Position, position) < 0.1f)
            {
                return candidate;
            }
        }
        return null;
    }

    private static bool IsSameOrientation(SmallGrid a, SmallGrid b, bool isChute)
    {
        if (isChute)
        {
            // For chutes, check that their RIGHT axes are aligned
            return Vector3.Dot(a.ThingTransform.right, b.ThingTransform.right) > 0.99f;
        }
        return Vector3.Dot(a.ThingTransform.forward, b.ThingTransform.forward) > 0.99f;
    }

    private static bool IsSameType(SmallGrid a, SmallGrid b)
    {
        return a.PrefabHash == b.PrefabHash;
    }
}
