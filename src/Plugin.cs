using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;

namespace ValPerfPatcher
{
    /// <summary>
    /// Runtime fixes for hot spots found with ValPerfMonitor. Each fix:
    ///  - only applies if the target mod is installed and the code still looks the way it was analysed
    ///    (a mod update that changes it makes the fix stand down instead of misbehaving);
    ///  - keeps the mod's behaviour identical, it only removes wasted work or garbage (the map icon order is the
    ///    one deliberate change);
    ///  - can be switched off on its own in the config.
    /// Nothing here edits other mods' files; it patches in memory at startup.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency(HearthBelowFix.TargetGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(AzuEpiBackpackFix.TargetGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(JotunnInputFix.TargetGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(DevcommandsPermissionFix.TargetGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(AdventureBackpacksProxyFix.TargetGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(CreatureLevelSectorTextFix.TargetGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(RiverheimLoadFix.TargetGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(RiverheimLoadFix.WorldhallaGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ChebyshevDistanceFix.VcpGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(BetterMapLocationPinsFix.TargetGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(SeasonalWaterCacheFix.SeasonalityGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(AutomaticFuelSmelterScanFix.TargetGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(MultiUserChestBlockResetFix.TargetGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(QuickStackContainerListFix.TargetGuid, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Guid = "valheimmods.ValPerfPatcher";
        public const string Name = "ValPerfPatcher";
        public const string Version = "1.0.33";

        private Harmony _harmony;

        private void Awake()
        {
            var harmony = _harmony = new Harmony(Guid);
            CheckSoftReferenceName();

            Apply("HearthBelow: skip idle zone sorting", HearthBelowFix.TargetGuid,
                "HearthBelow sorts all of its terrain zones every frame, even when none has work queued (~1 KB of garbage per frame). Skip the sort and the empty zone loop on those frames; its distant-terrain and visibility updates still run every frame.",
                () => HearthBelowFix.Apply(harmony));

            Apply("AzuExtendedPlayerInventory: cache backpack check", AzuEpiBackpackFix.TargetGuid,
                "AzuEPI's Adventure Backpacks compatibility asks 'is this item a backpack?' several times per frame, and each answer allocates (~2.5 KB of garbage per frame). Remember the answer per item type.",
                () => AzuEpiBackpackFix.Apply(harmony));

            Apply("AzuExtendedPlayerInventory: refresh the character preview only for your own gear", AzuEpiBackpackFix.TargetGuid,
                "AzuEPI re-renders its character preview (~1.1 ms) whenever any creature equips or unequips something, e.g. every monster that spawns with a weapon. Refresh it only when your own character does.",
                () => AzuEpiPreviewRefreshFix.Apply(harmony));

            Apply("AzuExtendedPlayerInventory: keep the vanity item lists from growing", AzuEpiBackpackFix.TargetGuid,
                "AzuEPI's vanity code remembers every item type it has looked at. MultiUserChest and AzuAutoStore give each item they move its own copy of its type, so the list grew by tens of thousands of entries while farming and never shrank. Empty the list when it passes 2,048 entries; anything still needed is worked out again.",
                () => AzuEpiVanityCacheFix.Apply(harmony));

            Apply("Jotunn: reuse gamepad button names", JotunnInputFix.TargetGuid,
                "Jotunn builds the string \"Joy!\" + button name on every input check (~80 per frame, ~2.4 KB of garbage per frame). Reuse one cached string per button.",
                () => JotunnInputFix.Apply(harmony));

            Apply("HearthBelow: reuse dig preview fit", HearthBelowDigPreviewFix.TargetGuid,
                "While a digging tool is held, HearthBelow's dig preview fits its rings to the ground every frame (up to 240 raycasts). While the aim stays put, reuse the last fit for up to 0.2 s. The preview looks and works the same; its settings are untouched.",
                () => HearthBelowDigPreviewFix.Apply(harmony));

            Apply("Server Devcommands: reuse permission section name", DevcommandsPermissionFix.TargetGuid,
                "Every permission check (several per frame) lowercases the same section name into a new string. Lowercase it once and reuse it.",
                () => DevcommandsPermissionFix.Apply(harmony));

            Apply("Adventure Backpacks: backpack check without garbage", AdventureBackpacksProxyFix.TargetGuid,
                "Adventure Backpacks checks every object's name on every ownership check (hundreds per frame), making garbage each time. This remembers the answer per object instead.",
                () => AdventureBackpacksProxyFix.Apply(harmony));

            Apply("Adventure Backpacks: item backpack check without garbage", AdventureBackpacksProxyFix.TargetGuid,
                "Adventure Backpacks asks whether each equipped item is a backpack many times per frame, making about 2 KB of garbage per frame with a full set of gear. This remembers the answer per item type and skips the extra list (Adventure Backpacks 2.4.6 and later skip that list themselves).",
                () => AdventureBackpacksItemCheckFix.Apply(harmony));

            var sectorText = Config.Bind("Creature Level & Loot Control", "Minimap level refresh seconds", 0.25f,
                new ConfigDescription("How often the minimap's area level text is rebuilt (the mod does it every frame). 0 = every frame.", new AcceptableValueRange<float>(0f, 2f)));
            CreatureLevelSectorTextFix.IntervalSeconds = sectorText.Value;
            sectorText.SettingChanged += (_, __) => CreatureLevelSectorTextFix.IntervalSeconds = sectorText.Value;
            Apply("Creature Level & Loot Control: minimap level text a few times per second", CreatureLevelSectorTextFix.TargetGuid,
                "The mod rebuilds the minimap's area level text every frame, making garbage each time. This rebuilds it at most every 'Minimap level refresh seconds'.",
                () => CreatureLevelSectorTextFix.Apply(harmony));

            Apply("Creature Level & Loot Control: copy the map only when its level circles are shown", CreatureLevelSectorTextFix.TargetGuid,
                "On every world load the mod keeps three copies of the whole map (192 MB, for the session) and redraws the map, even when its distance circles are off. Make the copies and the redraw only when the circles are shown.",
                () => CreatureLevelMapCirclesFix.Apply(harmony));

            Apply("Creature Level & Loot Control: ask the server for the time less often", CreatureLevelSectorTextFix.TargetGuid,
                "Every inventory teleport check (portals check every 0.5 s nearby, backpacks on every save and load) makes the mod ask the server for its time over the network, up to 100 times a second. The mod keeps that time moving forward itself, so ask at most every 10 seconds.",
                () => CreatureLevelServerTimeFix.Apply(harmony));

            Apply("BetterMap: name trader pins only when the map updates them", BetterMapLocationPinsFix.TargetGuid,
                "BetterMap looks up every location on the map on every frame to name the trader pins, although the game only adds or removes those pins every 5 seconds (~0.1 ms and ~0.8 KB of garbage per frame). Do it only on the frames where the game updated them.",
                () => BetterMapLocationPinsFix.Apply(harmony));

            Apply("BetterMap: forget map boats when leaving a world", BetterMapLocationPinsFix.TargetGuid,
                "BetterMap keeps the boats and carts it shows on the map in a list that survives logging out. The game renumbers its objects for every world session, so after logging out and back in without restarting, BetterMap fails to find an old boat and logs an error on every frame. Empty that list when a world starts; BetterMap adds the boats again on its next update.",
                () => BetterMapVehicleResetFix.Apply(harmony));

            Apply("AutomaticFuel: count smelters without searching everything", AutomaticFuelSmelterScanFix.TargetGuid,
                "Every time a smelter, kiln or furnace is created (entering a base, loading an area, the hammer's placement preview) AutomaticFuel searches every object Unity has loaded to count the smelters, about 35 ms with a big mod list. Search once per world and keep that list up to date as smelters are created and removed. Same count. AutomaticFuel 1.5.7 and later no longer searches; with it, this one steps aside.",
                () => AutomaticFuelSmelterScanFix.Apply(harmony));

            Apply("AutomaticFuel: anyone can switch a torch", AutomaticFuelSmelterScanFix.TargetGuid,
                "AutomaticFuel's torch switch key only works for the player the game counts as the fire's owner; everyone else gets 'Cannot toggle (not owner)'. Take ownership of the fire first, as the mod already does for smelters.",
                () => AutomaticFuelTorchSwitchFix.Apply(harmony));

            Apply("Seasonality: helpers added once after a relog", SeasonalWaterCacheFix.SeasonalityGuid,
                "On every world load Seasonality adds another fall-colour helper to each tree prefab and another frozen-water helper to the area template, so after each logout and login every tree and water area carries one more (each tree repeats the same colour work, each water area gets another collider and material copy; about 12,700 more objects per relog). Add them only when the prefab has none yet, as on the first world load.",
                () => SeasonalityRandomColorsFix.Apply(harmony));

            Apply("Creature Level & Loot Control: item data added once after a relog", CreatureLevelSectorTextFix.TargetGuid,
                "On every world load the mod adds another copy of its original-item-values record to every item (about 12,500 more objects per relog); it only ever reads the first one. Add it only when the item has none yet, as on the first world load.",
                () => CreatureLevelItemDataFix.Apply(harmony));

            Apply("MultiUserChest: forget old inventories when a world starts", MultiUserChestBlockResetFix.TargetGuid,
                "MultiUserChest keeps a slot-block record for every inventory it has seen and never removes one, so every chest it has touched stays in memory with all its items, even after the chest unloads or you change worlds. Empty that list when a world starts, and while playing drop the records with nothing blocked once there are more than 64; the mod makes a fresh record whenever it needs one.",
                () => MultiUserChestBlockResetFix.Apply(harmony));

            Apply("Quick Stack: forget unloaded containers", QuickStackContainerListFix.TargetGuid,
                "Quick Stack keeps every container it has seen in a list and only removes one when it is broken, so containers in areas you left (and in earlier world sessions) stay in the list for good and every quick stack or restock walks past them. Remove the unloaded ones just before each search. Same containers found.",
                () => QuickStackContainerListFix.Apply(harmony));

            // Applied by EarlyPlugin before other mods start; bound here so the switches are in this config file.
            Report(EarlyPlugin.VanillaFix,
                "Startup creates many English translation objects, and each one re-reads all 13 of the game's translation files (every language). Keep the words each file gives per language after the first read and add those instead. Mods' own translation hooks still run.",
                EarlyPlugin.VanillaResult);

            Report(EarlyPlugin.LocalizerFix,
                "Mods that bundle LocalizationManager (Warfare, Monstrum, Wizardry, HearthBelow, AzuEPI, Comfort Tweaks and others) search the whole BepInEx folder and re-read their translation files every time any translation object is set up (some once per game translation file). Reuse each mod's already loaded text after the first time.",
                EarlyPlugin.LocalizerResult);

            Report(EarlyPlugin.BundleFix,
                "Many mods ship LZMA-compressed asset bundles that Unity unpacks completely every time they load (RtD Ocean, More World Locations, Bestiary, Valheim Armory, OdinShip: about 8 s at every startup; More World Locations' location files whenever those locations load). For any mod, the first load converts a copy to LZ4 in the background (in BepInEx\\cache\\ValPerfPatcher, a few hundred MB); later loads use that copy, which is much faster. Same assets. Copies unused for 30 days are deleted.",
                EarlyPlugin.BundleResult);

            Report(EarlyPlugin.ConfigFix,
                "BepInEx rewrites a mod's whole config file after every new setting it adds, so a mod adding hundreds of settings while it starts writes its file hundreds of times (RtD Ocean: about 8.5 s at every startup); some do it on a world load (Comfort Tweaks: about 260 saves, 1.5 s). Until the main menu has started, and while a world loads until your character appears or your game connects to a server, hold those saves and write each file once. Same files; saves while playing are not held.",
                EarlyPlugin.ConfigResult);

            Apply("Base game: distance check without garbage", null,
                "The game's 'is this near the player?' distance check builds a small throwaway array on every call (about 50 bytes), and it runs thousands of times: about 600 KB every 2 seconds in the object ownership pass alone, plus building pieces, rocks, spawners and object loading. Same result, no array.",
                () => ChebyshevDistanceFix.Apply(harmony));

            var interval = Config.Bind("Base game", "Static object ground check interval", 2f,
                new ConfigDescription("Valheim re-checks every rock, stump and similar object for ground underneath about every 0.3 s, forever. " +
                                      "After a check that leaves an object where it is, wait this many seconds (with a little jitter) before checking it again. " +
                                      "An object can take up to this long to start falling after the ground under it is dug away. 0 = game default.",
                                      new AcceptableValueRange<float>(0f, 10f)));
            StaticPhysicsThrottle.IntervalSeconds = interval.Value;
            interval.SettingChanged += (_, __) => StaticPhysicsThrottle.IntervalSeconds = interval.Value;
            Apply("Base game: free unused path-finding tiles sooner near the link limit", null,
                "Path-finding joins its area tiles with links, and Unity allows only 65,535. Travelling fast past coasts full of creatures (sailing, portals) can keep enough tiles loaded to reach that, after which every new link fails and the game logs an error each time. Once more than 45,000 links are in use, and until they are back under 40,000, tiles nobody has used for 10 s are dropped instead of after the game's 60 s. Tiles in use are never dropped; otherwise nothing changes. ValheimCommunityPatch 0.37 and later has the same fix ('Fix Pathfinding Link Limit'); while that is on, this one steps aside.",
                () => PathfindingLinkLimitFix.Apply(harmony, Logger));

            Apply("Base game: throttle static object ground checks", null,
                "Fewer ground checks for objects that are already resting on the ground; see 'Static object ground check interval' under Base game.",
                () => StaticPhysicsThrottle.Apply(harmony));

            Apply("Base game: no log flood when standing still on ice", null,
                "A character standing still on slippery ground is turned towards where it has been sliding. Right after moving straight up or down (a teleport into a new area, a fall) that slide can be exactly zero, and then the game writes 'Look rotation viewing vector is zero' to the log every physics step (about 50 a second) until it moves, and slowly turns it towards north. Common with Seasonality's frozen water, where everyone slips: the player standing still on the ice is enough. With no slide the character just keeps facing the way it does; anything else is unchanged.",
                () => SlideStandStillFix.Apply(harmony, Logger));

            Apply("Base game: character save without the map freeze", null,
                "Every character save packs the whole explored map one pixel at a time and compresses it, freezing the game for about a tenth of a second. A server makes every player save on its 30-minute world save, and each game also saves on its own 30-minute timer. For those two saves the map is copied in about a millisecond and packed on another CPU thread into exactly the same data, and the save finishes a moment later; if the map hasn't changed since the last save, the last data is used again. Logging out, quitting, sleeping and the save command save the game's way, as before. Only the character file is involved, never the world.",
                () => MapSaveFix.Apply(harmony, Logger));

            Apply("Base game: world save without the full copy", null,
                "Before every world save (every 30 minutes on a server, and on a host's game) the game copies the data of every object in the world, though it only writes the areas that changed since the last save (often none). With a million objects that froze a server for a quarter to two thirds of a second each time, for every player. Copy only the objects that are about to be written: the same data goes into the same files. Mostly matters on a server or when hosting.",
                () => WorldSaveCopyFix.Apply(harmony, Logger));

            Apply("World: keep data of missing mods", null,
                "When a mod that adds locations or objects is missing or fails to load (removed, or broken by a game update), the game deletes its data from the world for good: location records not visited yet are dropped on the next save, and its objects are deleted as soon as a player comes near. Keep both, untouched, until the mod is back. Matters on a server or when hosting. Turn off for one session only if you removed a mod for good and want the game to clean up what it left.",
                () => MissingModDataKeepFix.Apply(harmony, Logger));

            var floatStep = Config.Bind("Base game", "Floating object sync step cm", 5f,
                new ConfigDescription("How far a floating crate, log or dropped item you own must move from where it was last sent before it is sent again. 0 = every change, as the game does.", new AcceptableValueRange<float>(0f, 50f)));
            FloatingSyncDeadbandFix.PositionStep = floatStep.Value / 100f;
            floatStep.SettingChanged += (_, __) => FloatingSyncDeadbandFix.PositionStep = floatStep.Value / 100f;
            var floatRate = Config.Bind("Base game", "Floating object updates per second", 5f,
                new ConfigDescription("At most how often a floating crate, log or dropped item you own is sent again while it bobs on waves (a sudden move of over 1 m or 20 degrees still goes at once). 0 = no limit, only the step above.", new AcceptableValueRange<float>(0f, 30f)));
            FloatingSyncDeadbandFix.UpdatesPerSecond = floatRate.Value;
            floatRate.SettingChanged += (_, __) => FloatingSyncDeadbandFix.UpdatesPerSecond = floatRate.Value;
            var fishRate = Config.Bind("Base game", "Fish updates per second", 5f,
                new ConfigDescription("At most how often a swimming fish your game controls is sent again (the game: about 25 times). One that turns or darts more than 15 cm off its expected path is sent at once; hooked, jumping and stranded fish are not limited. 0 = no limit.", new AcceptableValueRange<float>(0f, 30f)));
            FloatingSyncDeadbandFix.FishUpdatesPerSecond = fishRate.Value;
            fishRate.SettingChanged += (_, __) => FloatingSyncDeadbandFix.FishUpdatesPerSecond = fishRate.Value;
            Apply("Base game: floating objects sent less often", null,
                "Crates, logs and dropped items floating in water move a little on every frame, and the game sends each one to the server again every time (20-26 times a second each; a dozen floating crates near a base were about 60 KB/s of upload for one player). Send one again only once it has moved 'Floating object sync step cm' (under Base game), turned 2 degrees or changed speed by 0.1 m/s from what was last sent, and at most 'Floating object updates per second' times a second while it bobs on waves. Swimming fish are limited the same way ('Fish updates per second'). Creatures, ships and carts are not affected.",
                () => FloatingSyncDeadbandFix.Apply(harmony, Logger));

            Apply("Base game: creature walk and turn speeds sent less often", null,
                "Every creature you are near sends its walking, sideways and turning speed for its animation whenever it wobbles even slightly, so a creature is sent to the server again about 10 times a second even while it stands around (Skeletons and Draugr: three quarters of what they send). Send those speeds again only once they have changed by 0.1 from what was last sent; a speed that close to zero is sent as zero. Players are not affected; on your own screen nothing changes.",
                () => AnimSyncDeadbandFix.Apply(harmony, Logger));

            Apply("Base game: hide fish stuck in the air", null,
                "With other players around, fish can hang in the air above the water: a fish nobody was near stays where it was (often mid-jump), and when players come back it is handed to one of them, whose game may take a while to load it, while everyone else's game already shows it. Common when sailing together. On your game, a fish another player's game owns that has not moved for 3 seconds and is clearly above the water, not lying on anything, is not drawn until it moves again. Your own fish, moving or jumping fish, and fish lying on the shore or a deck always show. Only what you see changes.",
                () => StuckFishHideFix.Apply(harmony));

            Apply("Base game: hide sea creatures stuck above the water", null,
                "The same as for fish, for sea creatures (serpents, sharks, dolphins, whales, squid... from the game or any mod): one nobody was near stays where it was, often on a wave or mid-jump, and when players come back the game handed it to may take a while to load it, while everyone else's game already shows it floating above the water. Common in the distance with a large simulation distance. On your game, a sea creature another player's game owns that has not moved for 3 seconds and is clearly higher than it swims is not drawn until it moves again. Your own creatures, moving ones and ones at their swimming depth always show. Only what you see changes.",
                () => StuckSeaCreatureHideFix.Apply(harmony));

            Apply("Base game: no breeding error for creatures that cannot be tamed", null,
                "Every few seconds the game checks each creature that can breed, starting with whether it is tamed. Some mod creatures (Bestiary's fox) can breed but cannot be tamed, so that check fails with an error, every 30 s for every such creature near you. Only tamed creatures breed, so these are skipped instead. Same result, no errors.",
                () => UntameableProcreationFix.Apply(harmony));

            Apply("Base game: mod smoke puffs fade again", null,
                "Since Valheim 1.0.32 every smoke puff draws itself. A mod's puff made for an older version (Bestiary's fire drake attack) has nothing to draw, so it fails with an error and then stays where it is, invisible, until you leave the area. Such a puff gets the game's own smoke look, so it shows, rises and fades as before.",
                () => SmokePuffRendererFix.Apply(harmony, Logger));

            var snowCap = Config.Bind("Snow", "Snow cap percent", 10f,
                new ConfigDescription("How tall snow on capped pieces may get, as a share of the game's full snow height. 100 = no cap, 0 = no snow on capped pieces. " +
                                      "Only what you see changes; the snow saved on each piece is untouched.",
                                      new AcceptableValueRange<float>(0f, 100f)));
            var snowDeepNorth = Config.Bind("Snow", "Cap Deep North too", false,
                "Off: Deep North snow stays as the game draws it and only other biomes are capped (where Seasonality adds winter snow). On: cap it everywhere.");
            var snowScope = Config.Bind("Snow", "Cap applies to", SnowCapScope.Objects,
                "Objects: crafting stations (smelters, kilns, beehives, workbenches), furniture, chests, and resource stacks and piles, plus the 'Capped pieces'; walls, floors, roofs, beams, fences and other building parts keep the game's snow. " +
                "ListedPieces: only the 'Capped pieces'. AllPieces: every piece.");
            var snowPieces = Config.Bind("Snow", "Capped pieces", "",
                "Extra pieces to cap (prefab names, comma separated), e.g. a building part whose snow grows too tall. With 'Cap applies to' ListedPieces, only these.");
            SnowCapFix.CapPercent = snowCap.Value;
            SnowCapFix.IncludeDeepNorth = snowDeepNorth.Value;
            SnowCapFix.Scope = snowScope.Value;
            SnowCapFix.SetPieces(snowPieces.Value);
            snowScope.SettingChanged += (_, __) => { SnowCapFix.Scope = snowScope.Value; SnowCapFix.Refresh(); };
            snowPieces.SettingChanged += (_, __) => { SnowCapFix.SetPieces(snowPieces.Value); SnowCapFix.Refresh(); };
            snowCap.SettingChanged += (_, __) => { SnowCapFix.CapPercent = snowCap.Value; SnowCapFix.Refresh(); };
            snowDeepNorth.SettingChanged += (_, __) => { SnowCapFix.IncludeDeepNorth = snowDeepNorth.Value; SnowCapFix.Refresh(); };
            Apply("Base game: snow cap on objects", null,
                "The game's snow on pieces can grow about 1.3 m tall. On roofs and walls that looks right, but on small objects (beehives, smelters, kilns) it becomes a tall pillar, and Seasonality's 'Add Snow' brings every unroofed piece to full in winter. Draw snow on objects at most 'Snow cap percent' tall (settings under Snow); building parts keep the game's snow, and the Deep North is left as the game draws it unless 'Cap Deep North too' is on. Only what you see changes.",
                () => SnowCapFix.Apply(harmony));

            // In Awake, not Start: a dedicated server starts its world from FejdStartup.Awake (ParseServerArguments),
            // before plugins' Start runs. Worldhalla is a soft dependency, so it has already loaded and patched.
            Apply("Riverheim: start building the world early", RiverheimLoadFix.WorldhallaGuid,
                "Riverheim (through Worldhalla, which also runs other world generators) builds its whole world map (about 5.5 s) only after the game has paused and loaded the scene. Start the same build in the background as soon as a world is started from the menu or a dedicated server starts, so it runs during that wait. When joining a server, start the world that server had last time as soon as Join is pressed; it is only used if the server sends the same world, generator and settings. Same world.",
                () => RiverheimLoadFix.ApplyHeadStart(harmony, Logger));
        }

        // After every plugin's Awake: fixes for code bundled into mods that may load after this one.
        private void Start()
        {
            Apply("CreatureManager mods: reuse spawn entries", null,
                "Mods that bundle CreatureManager (Bestiary, Air Animals, Land Animals and others) rebuild all their creature spawn entries from config every time an area loads (reflection per creature, about 0.35 ms per area with Bestiary). Build them once and reuse them until one of that mod's settings changes.",
                () => CreatureManagerSpawnFix.Apply(_harmony, Logger));

            Apply("Inventory borders: mod slot lookups without garbage", null,
                "Mods that draw on inventory slots (AzuAutoStore's favourite borders, Recycle_N_Reclaim's trash borders and others) look their picture up again on every slot each frame while the inventory is open, with a search that makes garbage (about 35 KB and 13 KB per frame for those two), which leads to garbage collection freezes. Remember which child was found under each slot instead; the search still runs when a slot is new or rebuilt. Same results.",
                () => InventoryBorderFindFix.Apply(_harmony, Logger));

            Apply("Inventory: shared favourites", null,
                "Quick Stack - Store - Sort - Trash - Restock, AzuAutoStore, AzuExtendedPlayerInventory and other mods with the same favouriting code each read the favourites only at login and then keep their own copy, so starring or unstarring an item through one is not seen by the others until the next login: borders seem stuck, and AzuAutoStore stores a newly starred item. Make all of them use the same favourites, combining what each had. Trash marks stay separate. Not a performance fix.",
                () => SharedFavoritesFix.Apply(_harmony, Logger));

            Apply("Vegetation: no stacked copies in new areas", null,
                "Some vegetation asks for groups of plants but gives them no spread, so the extra plants of a group land exactly on the first one: invisible copies that cost as much as real ones and stay in the world (RtD Ocean's seaweed, ocean bushes, ocean rocks and land plants: about half of them). In newly generated areas, place one per group instead. Areas already generated are not changed.",
                () => StackedVegetationFix.Apply(_harmony, Logger));

            Apply("Base game: biome map on all CPU cores", null,
                "Every world load the game looks up the biome and height of 4 million map points one by one (about 2.8 s on a normal world, about 5 s with Riverheim). These lookups are safe to run side by side (the game already does so for terrain), so split them across CPU cores. Same map. Only while no other mod hooks those lookups (Worldhalla, which Riverheim runs on, is fine).",
                () => BiomeMapParallelFix.Apply(_harmony, Logger));

            Apply("World: remove stacked mod plants", null,
                "Off by default: changes the world. Mod vegetation that asks for groups with no spread (RtD Ocean's seaweed and others) left invisible copies exactly on top of plants in areas generated before 'Vegetation: no stacked copies in new areas' (or generated on a server without it), about a third of the seaweed near coasts. When on, the extra copy on a spot is deleted from the world once your game owns that area, one plant stays. Never the game's own plants, pickable plants or anything built.",
                () => StackedVegetationCleanup.Apply(_harmony, Logger), defaultOn: false);

            Apply("Seasonality with ValheimCommunityPatch: water keeps moving after a season change", ChebyshevDistanceFix.VcpGuid,
                "ValheimCommunityPatch remembers each water area's surface look and only animates that. When Seasonality freezes or thaws the water it swaps that look, and the water you see stops moving while the waves go on: boats and fish seem to float above or sink into it until you relog. Let ValheimCommunityPatch pick up the new look right after Seasonality swaps it. ValheimCommunityPatch 0.37 and later does this itself (better: it also redoes the water's depth and wind setup); with it, this one steps aside.",
                () => SeasonalWaterCacheFix.Apply(_harmony));

            var leftAlone = Config.Bind("Seasonality", "Creatures left alone by the ice fix",
                "Neck, Seal, Seal_Pup, Neck_RtD, NeckSummon_RtD",
                "Creatures (prefab names, comma separated) that 'Seasonality: fish and sea creatures stay under the ice' never moves under the ice: amphibious ones that also live on shore, which may walk on the ice.");
            SeasonalityFishUnderIceFix.SetLeftAlone(leftAlone.Value);
            leftAlone.SettingChanged += (_, __) => SeasonalityFishUnderIceFix.SetLeftAlone(leftAlone.Value);
            Apply("Seasonality: fish and sea creatures stay under the ice", SeasonalWaterCacheFix.SeasonalityGuid,
                "In winter Seasonality freezes the water into a solid floor, but fish keep jumping and swimming just under the surface, and sea creatures (serpents, sharks, dolphins, whales, from the game or any mod) swim with their backs out of the water, so they end up on top of the ice. While the water is frozen, fish don't jump and swim at least a metre under the ice, sea creatures swim just deep enough to stay fully under it (fins included, with no ripples showing on the ice), and any found on the ice (except fish a player put down there) are put back under (where the water is deep enough). Tamed or ridden creatures are left alone, and so are Necks, seals and other shore creatures (the list 'Creatures left alone by the ice fix' under Seasonality). When the water thaws, everything swims as normal.",
                () => SeasonalityFishUnderIceFix.Apply(_harmony));

            Apply("Seasonality: icebergs do not fly around when they appear", SeasonalWaterCacheFix.SeasonalityGuid,
                "In winter Seasonality places icebergs and shore ice at the water line, which with 'Water Freezes' on is also its solid ice floor, so pieces with physics start inside that floor and get flung around as they appear. Let Seasonality's ice pieces pass through its ice floor, and push them gently out of anything else they appear inside. They still float, drift and can be rammed. They only exist in winter, so nothing else changes.",
                () => SeasonalityIceStillFix.Apply(_harmony));

            Apply("Seasonality: only players slide on the ice", SeasonalWaterCacheFix.SeasonalityGuid,
                "Seasonality makes every character on its frozen water slip, creatures included. Slipping creatures keep speeding up, can barely steer, and hits can send them far across the ice; one standing still also makes the game write a warning to the log every physics step. Keep the sliding for players (skating) and let creatures and enemies walk on the ice normally.",
                () => SeasonalityIceGripFix.Apply(_harmony));

            Apply("Seasonality: season change finishes", SeasonalWaterCacheFix.SeasonalityGuid,
                "Seasonality never takes broken shore-ice pieces off its list when they are mined or their area unloads, so the next season change fails on a piece that is gone and stops halfway: the world already looks like the new season, but the season name on the screen keeps the old one, and winter ice can keep being added to new areas. Remove the gone pieces from that list just before the season change goes through it. Seasonality 3.8.5 and later no longer fail on them, but the list still keeps growing; this keeps it short.",
                () => SeasonalitySeasonChangeFix.Apply(_harmony));

            Apply("Seasonality: winter snow on every unroofed piece", SeasonalWaterCacheFix.SeasonalityGuid,
                "Seasonality clears the winter snow from any piece the game thinks has a roof. The game's roof check looks straight up from the piece, but also counts the floor the piece stands on when the piece sits slightly sunk into it, so identical pieces side by side (kilns on a stone floor) get snow or none by chance. For winter snow, only count what is really above the piece, checked every few seconds instead of every second. The game's own roof check (rain wear, Deep North snow) is unchanged.",
                () => SeasonalitySnowRoofFix.Apply(_harmony));

            Apply("Farming: no error for the planting preview", FarmingGhostPlantFix.TargetGuid,
                "Every seed you plant makes the game rebuild the see-through planting preview, and Farming's plant hook then tries to save your farming skill on that preview, which can't hold it: one error with a full stack trace in the log per seed (473 in one 2.5 h session), a small stutter each time. Skip Farming's hook for the preview only; real plants get your skill as before.",
                () => FarmingGhostPlantFix.Apply(_harmony));

            Apply("Longship Upgrades: ship check without garbage", LongshipUpgradesShipCheckFix.TargetGuid,
                "Longship Upgrades checks every ship on every physics step (50 times a second) to see whether it is a longship with its mast removed, and works that out from the ship's name, making garbage each time (about 5 KB a second per ship nearby). Use the ship's saved type number instead. Same result.",
                () => LongshipUpgradesShipCheckFix.Apply(_harmony));

            Apply("Map: other players on top", null,
                "The map draws icons in the order they were made, so other players' icons often end up hidden under other pins. Keep them on top. While TargetPortal's portal map is open, its portal icons stay above the players.",
                () => PlayerPinsOnTopFix.Apply(_harmony, Logger));
        }

        private void Report(string name, string description, string result)
        {
            Config.Bind("Fixes", name, true, description);
            if (result == null)
            {
                if (name == EarlyPlugin.LocalizerFix)
                {
                    TranslationLoadFix.PatchNewCopies();
                    Logger.LogInfo($"{name}: applied ({TranslationLoadFix.CopiesPatched} copies so far" +
                                   (TranslationLoadFix.CopiesSkipped > 0 ? $", {TranslationLoadFix.CopiesSkipped} look different and were left alone" : "") + ").");
                }
                else if (name == EarlyPlugin.BundleFix)
                    Logger.LogInfo($"{name}: applied ({BundleCacheFix.LoadedFromCopy} loaded from the fast copy so far" +
                                   (BundleCacheFix.Queued > 0 ? $", {BundleCacheFix.Queued} being converted for the next launch ({BundleCacheFix.SourceMegabytes:F0} MB)" : "") + ").");
                else Logger.LogInfo($"{name}: applied.");
            }
            else if (result == "off in config") Logger.LogInfo($"{name}: off in config.");
            else Logger.LogWarning($"{name}: not applied - {result}");
        }

        /// <summary>
        /// A type from an installed mod, looked up in that mod's own DLL. AccessTools.TypeByName goes through every
        /// type of every loaded assembly (0.1-0.3 s per call in a big profile); it stays as the fallback unless
        /// fallback is false (for a type that only some versions of the mod have).
        /// </summary>
        internal static Type ModType(string guid, string fullName, bool fallback = true)
        {
            if (Chainloader.PluginInfos.TryGetValue(guid, out var info) && info.Instance != null)
            {
                var type = info.Instance.GetType().Assembly.GetType(fullName, false);
                if (type != null) return type;
            }
            return fallback ? AccessTools.TypeByName(fullName) : null;
        }

        // A static or instance field declared on the type, or null. Plain reflection: AccessTools logs a warning for
        // a field that is missing, and these checks expect some to be missing in other versions.
        internal static FieldInfo FieldOrNull(Type type, string name) =>
            type?.GetField(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);

        // An installed mod's version, for log lines.
        internal static string VersionOf(string guid) =>
            Chainloader.PluginInfos.TryGetValue(guid, out var info) ? info.Metadata.Version.ToString() : "?";

        // The name of the mod a DLL belongs to, for log lines (the DLL's name if it isn't a plugin's).
        internal static string ModName(Assembly asm)
        {
            foreach (var info in Chainloader.PluginInfos.Values)
                if (info.Instance != null && info.Instance.GetType().Assembly == asm)
                    return info.Metadata.Name;
            return asm?.GetName().Name ?? "?";
        }

        // A fix returning this (plus the other mod's name) stands down quietly: that mod already does the same job.
        internal const string AlreadyDone = "already done by ";
        // A fix returning this (plus why) stands down quietly: a second mod it needs is not installed.
        internal const string NotNeeded = "not needed: ";

        // Valheim 1.0.30 renamed SoftReference.Name to name; ValPerfPatcher.Preloader (BepInEx\patchers) adds Name back
        // for mods built before that (Jotunn 2.30.2: More World Locations' locations and rooms). Say so loudly if it is missing.
        private void CheckSoftReferenceName()
        {
            try
            {
                var type = typeof(SoftReferenceableAssets.SoftReference<UnityEngine.GameObject>);
                if (type.GetProperty("Name") != null || type.GetProperty("name") == null) return;
                Logger.LogError("ValPerfPatcher.Preloader.dll is missing from BepInEx\\patchers (only the plugin is installed). " +
                                "Mods built before Valheim 1.0.30 that use SoftReference.Name will fail: Jotunn then registers no More World Locations " +
                                "locations or dungeon rooms. Install the whole ValPerfPatcher package (plugins and patchers folders), especially on a server.");
            }
            catch (Exception) { }
        }

        private void Apply(string name, string targetGuid, string description, Func<string> apply, bool defaultOn = true)
        {
            ConfigEntry<bool> enabled;
            try
            {
                enabled = Config.Bind("Fixes", name, defaultOn, description);
            }
            catch (Exception e)
            {
                // One bad entry (e.g. a character BepInEx refuses in the name) must not stop the fixes after it.
                Logger.LogWarning($"{name}: not applied - its config entry could not be made ({e.Message})");
                return;
            }
            if (!enabled.Value)
            {
                Logger.LogInfo($"{name}: off in config.");
                return;
            }
            if (targetGuid != null && !Chainloader.PluginInfos.ContainsKey(targetGuid))
            {
                Logger.LogInfo($"{name}: {targetGuid} not installed, nothing to do.");
                return;
            }
            try
            {
                string problem = apply();
                if (problem == null) Logger.LogInfo($"{name}: applied.");
                else if (problem.StartsWith(AlreadyDone)) Logger.LogInfo($"{name}: {problem}, nothing to do.");
                else if (problem.StartsWith(NotNeeded)) Logger.LogInfo($"{name}: {problem.Substring(NotNeeded.Length)}, nothing to do.");
                else Logger.LogWarning($"{name}: not applied - {problem}");
            }
            catch (Exception e)
            {
                Logger.LogWarning($"{name}: not applied - {e.GetType().Name}: {e.Message}");
            }
        }
    }
}
