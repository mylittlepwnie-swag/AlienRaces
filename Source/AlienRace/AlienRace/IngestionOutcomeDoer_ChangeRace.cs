namespace AlienRace
{
    using RimWorld;
    using System.Collections.Generic;
    using System.Linq;
    using Verse;
    using UnityEngine;

    public class IngestionOutcomeDoer_ChangeRace : IngestionOutcomeDoer
    {
        public ThingDef targetRace;

        protected override void DoIngestionOutcomeSpecial(Pawn pawn, Thing ingested, int ingestedCount)
        {
            if (targetRace == null)
            {
                Log.Error($"AlienRaces: IngestionOutcomeDoer_ChangeRace has no targetRace defined for {ingested?.def?.defName ?? "unknown item"}");
                return;
            }

            if (!targetRace.race?.Humanlike ?? true)
            {
                Log.Error($"AlienRaces: targetRace {targetRace.defName} is not humanlike, cannot transform pawn");
                return;
            }

            if (pawn?.def == null)
            {
                Log.Error("AlienRaces: Cannot change race of null pawn");
                return;
            }

            if (pawn.def == targetRace)
            {
                Messages.Message($"{pawn.LabelShort} is already a {targetRace.LabelCap}.", pawn, MessageTypeDefOf.RejectInput);
                return;
            }

            TransformPawnRace(pawn, targetRace);
        }

        public static void TransformPawnRace(Pawn pawn, ThingDef newRace)
        {
            // Store important data before transformation
            string oldRaceLabel = pawn.def.LabelCap;
            Map map = pawn.Map;
            IntVec3 position = pawn.Position;
            Faction faction = pawn.Faction;

            // Store pawn state
            Pawn_StoryTracker oldStory = pawn.story;
            Pawn_SkillTracker oldSkills = pawn.skills;
            Pawn_HealthTracker oldHealth = pawn.health;
            Pawn_RecordsTracker oldRecords = pawn.records;
            Pawn_RelationsTracker oldRelations = pawn.relations;
            Pawn_NeedsTracker oldNeeds = pawn.needs;
            Pawn_GuestTracker oldGuest = pawn.guest;
            Pawn_InventoryTracker oldInventory = pawn.inventory;
            Pawn_EquipmentTracker oldEquipment = pawn.equipment;
            Pawn_ApparelTracker oldApparel = pawn.apparel;
            Pawn_WorkSettings oldWorkSettings = pawn.workSettings;
            Pawn_TimetableTracker oldTimetable = pawn.timetable;
            Pawn_DraftController oldDrafted = pawn.drafter;
            Pawn_TrainingTracker oldTraining = pawn.training;
            Pawn_PlayerSettings oldPlayerSettings = pawn.playerSettings;
            Pawn_AgeTracker oldAge = pawn.ageTracker;
            Name oldName = pawn.Name;
            Gender oldGender = pawn.gender;
            bool oldDead = pawn.Dead;

            // Get old AlienComp data if it exists
            AlienPartGenerator.AlienComp oldAlienComp = pawn.GetComp<AlienPartGenerator.AlienComp>();
            Dictionary<string, AlienPartGenerator.ExposableValueTuple<Color, Color>> oldColorChannels = null;
            if (oldAlienComp != null)
            {
                oldColorChannels = new Dictionary<string, AlienPartGenerator.ExposableValueTuple<Color, Color>>(oldAlienComp.ColorChannels);
            }

            // Change the race
            ThingDef oldRace = pawn.def;
            pawn.def = newRace;

            // Reinitialize components that depend on race
            if (pawn.story != null)
            {
                pawn.story.Notify_DisallowedTraitsChanged();

                // Regenerate graphics
                pawn.Drawer.renderer.SetAllGraphicsDirty();
            }

            // Reinitialize AlienComp
            if (newRace is ThingDef_AlienRace)
            {
                AlienPartGenerator.AlienComp newAlienComp = pawn.GetComp<AlienPartGenerator.AlienComp>();
                if (newAlienComp != null)
                {
                    // Force regeneration of color channels for new race
                    newAlienComp.ColorChannels.Clear();
                    var channels = newAlienComp.ColorChannels; // This will regenerate them

                    // Try to preserve some colors if possible
                    if (oldColorChannels != null)
                    {
                        // Preserve hair color if both races have it
                        if (oldColorChannels.TryGetValue("hair", out var hairColor) &&
                            newAlienComp.ColorChannels.ContainsKey("hair"))
                        {
                            newAlienComp.OverwriteColorChannel("hair", hairColor.first, hairColor.second);
                            pawn.story.HairColor = hairColor.first;
                        }
                    }
                }
            }

            // Remove restricted traits for new race
            if (newRace is ThingDef_AlienRace alienRace && pawn.story?.traits != null)
            {
                List<Trait> traitsToRemove = new List<Trait>();
                foreach (Trait trait in pawn.story.traits.allTraits)
                {
                    if (alienRace.alienRace.generalSettings.disallowedTraits?.Contains(trait.def) ?? false)
                    {
                        traitsToRemove.Add(trait);
                    }
                }

                foreach (Trait trait in traitsToRemove)
                {
                    pawn.story.traits.allTraits.Remove(trait);
                }

                // Add forced traits if any
                if (alienRace.alienRace.generalSettings.forcedRaceTraitEntries != null)
                {
                    foreach (var forcedTraitEntry in alienRace.alienRace.generalSettings.forcedRaceTraitEntries)
                    {
                        if (Rand.Value <= forcedTraitEntry.chance)
                        {
                            Trait newTrait = new Trait(forcedTraitEntry.defName, forcedTraitEntry.degree);
                            if (!pawn.story.traits.HasTrait(forcedTraitEntry.defName))
                            {
                                pawn.story.traits.GainTrait(newTrait);
                            }
                        }
                    }
                }
            }

            // Handle backstories - try to keep compatible ones or generate new ones
            if (pawn.story != null)
            {
                // Check if current backstories are compatible
                bool childhoodValid = pawn.story.Childhood == null ||
                    AlienBackstoryDef.IsBackstoryAllowed(pawn.story.Childhood, newRace);
                bool adulthoodValid = pawn.story.Adulthood == null ||
                    AlienBackstoryDef.IsBackstoryAllowed(pawn.story.Adulthood, newRace);

                if (!childhoodValid)
                {
                    pawn.story.Childhood = PawnBioAndNameGenerator.TryGetRandomUnusedBackstoryThatMatches(
                        pawn, BackstorySlot.Childhood,
                        bs => AlienBackstoryDef.IsBackstoryAllowed(bs, newRace));
                }

                if (!adulthoodValid && pawn.DevelopmentalStage.Adult())
                {
                    pawn.story.Adulthood = PawnBioAndNameGenerator.TryGetRandomUnusedBackstoryThatMatches(
                        pawn, BackstorySlot.Adulthood,
                        bs => AlienBackstoryDef.IsBackstoryAllowed(bs, newRace));
                }
            }

            // Update graphics
            pawn.Drawer.renderer.SetAllGraphicsDirty();
            PortraitsCache.SetDirty(pawn);
            GlobalTextureAtlasManager.TryMarkPawnFrameSetDirty(pawn);

            // Notify the pawn of changes
            pawn.health?.capacities?.Notify_CapacityLevelsDirty();
            pawn.needs?.mood?.thoughts?.situational?.Notify_SituationalThoughtsDirty();

            // Send transformation message
            Messages.Message(
                $"{pawn.LabelShort} has been transformed from {oldRaceLabel} into {newRace.LabelCap}!",
                pawn,
                MessageTypeDefOf.PositiveEvent
            );

            // Apply a transformation hediff for visual/gameplay feedback
            HediffDef transformationHediff = HediffDefOf.CryptosleepSickness; // Temporary disorientation
            if (transformationHediff != null)
            {
                Hediff existingHediff = pawn.health.hediffSet.GetFirstHediffOfDef(transformationHediff);
                if (existingHediff != null)
                {
                    pawn.health.hediffSet.hediffs.Remove(existingHediff);
                }
                Hediff hediff = HediffMaker.MakeHediff(transformationHediff, pawn);
                hediff.Severity = 0.5f;
                pawn.health.AddHediff(hediff);
            }

            // Log the transformation
            if (pawn.IsColonist)
            {
                Find.LetterStack.ReceiveLetter(
                    "LetterLabelRaceTransformation".Translate(),
                    "LetterRaceTransformation".Translate(pawn.LabelShort, oldRaceLabel, newRace.LabelCap),
                    LetterDefOf.PositiveEvent,
                    pawn
                );
            }
        }

        public override IEnumerable<StatDrawEntry> SpecialDisplayStats(ThingDef parentDef)
        {
            if (parentDef.IsDrug && chance >= 1f)
            {
                yield return new StatDrawEntry(
                    StatCategoryDefOf.Drug,
                    "HAR_TransformsInto".Translate(),
                    targetRace?.LabelCap ?? "Unknown",
                    "HAR_TransformsIntoDesc".Translate(),
                    99999
                );
            }
        }
    }
}
