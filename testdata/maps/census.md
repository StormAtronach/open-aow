# Census of the published custom maps

A census tool wrote this file. Do not edit it by hand.

The subject set is the 16 published custom maps in this folder. The owner added them to a GOG v1.36 installation on 2026-12-16. The comparison set is the 23 shipped maps in `Scenario/Custom` of that installation. The scenario set is `Release/Release.hss`.

A city is an object of class `City`. An army is an object of class `Army`. `ArmyHexSprite` is counted beside it so a double count is visible. A resource is a `Mine`, `ManaCrystals`, `PowerNode`, `AirNode`, `DeathNode`, `EarthNode`, `FireNode`, `LifeNode` or `WaterNode`. A structure is an object whose class inherits `Structure`, on the `HexLevel` of the enclosing `MapLevel`. A terrain placement is a `TerrainMapObject` whose scenario-set resource has a non-negative `TerrainType`, on that same level. `WaterHex` and `BorderHex` placements are listed on their own. A structure `TerrainList` is the terrain the structure allows and is not a placement. An object kind is a `$class` in the map document. Objects outside a `MapLevel` are level -1. Terrain type names match `Aow.Game.World.Map.TerrainType`.

## Summary

- Unusual terrain: level -1 Dirt (A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm, World of Paradise.hsm). level 1 Desert (A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm, Athendore.hsm, The Green Azaranor.hsm, World of Paradise.hsm). level 1 Grass (A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm, Altar of the Godsv2.1.hsm, Athendore.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm, World of Paradise.hsm). level 1 Snow (A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm, The Green Azaranor.hsm, World of Paradise.hsm). level 1 Steppe (A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm, Altar of the Godsv2.1.hsm, Athendore.hsm, The Green Azaranor.hsm). level 1 Wasteland (Altar of the Godsv2.1.hsm, Athendore.hsm, World of Paradise.hsm). level 2 Desert (Athendore.hsm, Legends Of Hectoraze v2.hsm). level 2 Grass (Altar of the Godsv2.1.hsm, An Uneasy Silence.hsm, Athendore.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm, World of Paradise.hsm). level 2 Snow (An Uneasy Silence.hsm, Athendore.hsm, Legends Of Hectoraze v2.hsm, World of Paradise.hsm). level 2 Steppe (Altar of the Godsv2.1.hsm, Athendore.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm). level 2 Wasteland (Altar of the Godsv2.1.hsm, An Uneasy Silence.hsm, Athendore.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm, World of Paradise.hsm).
- Unusual structures: level 1 AltarOfFire (Athendore.hsm, The Green Azaranor.hsm). level 1 AltarOfLife (Athendore.hsm). level 1 AltarOfLightning (Altar of the Godsv2.1.hsm, Athendore.hsm, The Green Azaranor.hsm). level 1 AltarOfPestilence (Altar of the Godsv2.1.hsm, Athendore.hsm). level 1 Farm (Altar of the Godsv2.1.hsm, Athendore.hsm, The Green Azaranor.hsm). level 1 Pyramid (Athendore.hsm, The Green Azaranor.hsm). level 2 AirNode (Athendore.hsm, Coming of the Dread Lord.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm). level 2 AltarOfDeath (Legends Of Hectoraze v2.hsm, World of Paradise.hsm). level 2 AltarOfFire (Athendore.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm). level 2 AltarOfIce (Legends Of Hectoraze v2.hsm). level 2 AltarOfLightning (Altar of the Godsv2.1.hsm, Athendore.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm). level 2 AltarOfPestilence (Athendore.hsm, Legends Of Hectoraze v2.hsm). level 2 Arena (All Things Unequal.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm). level 2 BloodShrine (After the Great Falls.hsm, All Things Unequal.hsm, Altar of the Godsv2.1.hsm, Athendore.hsm, Banned.hsm, Coming of the Dread Lord.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm, World of Paradise.hsm). level 2 DeathNode (A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm, After the Great Falls.hsm, All Things Unequal.hsm, Athendore.hsm, Banned.hsm, Coming of the Dread Lord.hsm, Forge Of War (v.1.02).hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm, World of Paradise.hsm, serpentis.hsm). level 2 Dungeon (After the Great Falls.hsm, Altar of the Godsv2.1.hsm, An Uneasy Silence.hsm, Athendore.hsm, Banned.hsm, Coming of the Dread Lord.hsm, Forge Of War (v.1.02).hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, World of Paradise.hsm, serpentis.hsm). level 2 EarthNode (Athendore.hsm, Banned.hsm, Coming of the Dread Lord.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, serpentis.hsm). level 2 Farm (Altar of the Godsv2.1.hsm, Athendore.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm). level 2 LifeNode (Altar of the Godsv2.1.hsm, Athendore.hsm, Coming of the Dread Lord.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, World of Paradise.hsm). level 2 MagicSanctuary (Athendore.hsm, Coming of the Dread Lord.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm). level 2 MonsterLair (Altar of the Godsv2.1.hsm, An Uneasy Silence.hsm, Athendore.hsm, Banned.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm, World of Paradise.hsm, serpentis.hsm). level 2 Pyramid (Athendore.hsm, Legends Of Hectoraze v2.hsm). level 2 ReflectingPool (Altar of the Godsv2.1.hsm, Athendore.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, World of Paradise.hsm, serpentis.hsm). level 2 Ruin (After the Great Falls.hsm, Altar of the Godsv2.1.hsm, An Uneasy Silence.hsm, Athendore.hsm, Banned.hsm, Coming of the Dread Lord.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm, serpentis.hsm). level 2 Shipyard (All Things Unequal.hsm, Altar of the Godsv2.1.hsm, Athendore.hsm, Banned.hsm, Legends Of Hectoraze v2.hsm, World of Paradise.hsm, serpentis.hsm). level 2 SpringOfLife (Altar of the Godsv2.1.hsm, Athendore.hsm, Coming of the Dread Lord.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm, World of Paradise.hsm, serpentis.hsm). level 2 Tower (After the Great Falls.hsm, All Things Unequal.hsm, Altar of the Godsv2.1.hsm, An Uneasy Silence.hsm, Athendore.hsm, Banned.hsm, Coming of the Dread Lord.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm, World of Paradise.hsm, serpentis.hsm). level 2 WaterNode (Athendore.hsm, Banned.hsm, Coming of the Dread Lord.hsm, Legends Of Hectoraze v2.hsm, serpentis.hsm). level 2 WizardsTower (After the Great Falls.hsm, Altar of the Godsv2.1.hsm, An Uneasy Silence.hsm, Athendore.hsm, Banned.hsm, Coming of the Dread Lord.hsm, Forge Of War (v.1.02).hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm, World of Paradise.hsm, serpentis.hsm).
- Object kinds absent from the shipped maps: DurationAbilityData (After the Great Falls.hsm, All Things Unequal.hsm, Altar of the Godsv2.1.hsm, Athendore.hsm, Legends Of Hectoraze v2.hsm, World of Paradise.hsm, serpentis.hsm). FlagMessageEvent (A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm, After the Great Falls.hsm, All Things Unequal.hsm, Altar of the Godsv2.1.hsm, Athendore.hsm, Coming of the Dread Lord.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, World of Paradise.hsm, serpentis.hsm). ItemHexSprite (After the Great Falls.hsm, All Things Unequal.hsm, An Uneasy Silence.hsm, Athendore.hsm, Banned.hsm, Coming of the Dread Lord.hsm, Legends Of Hectoraze v2.hsm, World of Paradise.hsm, serpentis.hsm). OverlayObject (An Uneasy Silence.hsm, Athendore.hsm, Cults and Keepers.hsm, Legends Of Hectoraze v2.hsm, World of Paradise.hsm). UnitEnchantment (After the Great Falls.hsm, World of Paradise.hsm). UnitEnchantmentAbilityData (After the Great Falls.hsm, World of Paradise.hsm).
- WaterHex and BorderHex absent from the shipped maps: level 1 WaterHex (The Green Azaranor.hsm). level 2 WaterHex (Athendore.hsm, Legends Of Hectoraze v2.hsm).
- Above the shipped maximum: AirNode 6 above shipped maximum 5 (After the Great Falls.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm, The Green Azaranor.hsm, serpentis.hsm). AirNode 7 above shipped maximum 5 (Athendore.hsm, Coming of the Dread Lord.hsm). DeathNode 12 above shipped maximum 4 (Coming of the Dread Lord.hsm). DeathNode 5 above shipped maximum 4 (After the Great Falls.hsm, Cults and Keepers.hsm, Land of Merhal v1.2.hsm). DeathNode 6 above shipped maximum 4 (Athendore.hsm, serpentis.hsm). EarthNode 15 above shipped maximum 3 (serpentis.hsm). EarthNode 4 above shipped maximum 3 (An Uneasy Silence.hsm, World of Paradise.hsm). EarthNode 6 above shipped maximum 3 (Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm). EarthNode 7 above shipped maximum 3 (Athendore.hsm). EarthNode 8 above shipped maximum 3 (Coming of the Dread Lord.hsm). EarthNode 9 above shipped maximum 3 (After the Great Falls.hsm). FireNode 10 above shipped maximum 4 (Coming of the Dread Lord.hsm). FireNode 11 above shipped maximum 4 (serpentis.hsm). FireNode 5 above shipped maximum 4 (Legends Of Hectoraze v2.hsm). FireNode 6 above shipped maximum 4 (Cults and Keepers.hsm). FireNode 7 above shipped maximum 4 (After the Great Falls.hsm). FireNode 8 above shipped maximum 4 (An Uneasy Silence.hsm). FireNode 9 above shipped maximum 4 (Athendore.hsm). LifeNode 4 above shipped maximum 3 (A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm, An Uneasy Silence.hsm, Athendore.hsm, World of Paradise.hsm). LifeNode 5 above shipped maximum 3 (Cults and Keepers.hsm, Land of Merhal v1.2.hsm, Legends Of Hectoraze v2.hsm). LifeNode 6 above shipped maximum 3 (Coming of the Dread Lord.hsm). LifeNode 8 above shipped maximum 3 (The Green Azaranor.hsm, serpentis.hsm). ManaCrystals 14 above shipped maximum 13 (Legends Of Hectoraze v2.hsm). ManaCrystals 168 above shipped maximum 13 (The Green Azaranor.hsm). ManaCrystals 21 above shipped maximum 13 (Land of Merhal v1.2.hsm). ManaCrystals 23 above shipped maximum 13 (All Things Unequal.hsm). ManaCrystals 27 above shipped maximum 13 (Banned.hsm). ManaCrystals 30 above shipped maximum 13 (Athendore.hsm). ManaCrystals 32 above shipped maximum 13 (Coming of the Dread Lord.hsm). ManaCrystals 75 above shipped maximum 13 (serpentis.hsm). Mine 139 above shipped maximum 24 (Coming of the Dread Lord.hsm). Mine 32 above shipped maximum 24 (Banned.hsm, Cults and Keepers.hsm). Mine 35 above shipped maximum 24 (A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm). Mine 41 above shipped maximum 24 (Forge Of War (v.1.02).hsm). Mine 48 above shipped maximum 24 (An Uneasy Silence.hsm). Mine 51 above shipped maximum 24 (TheRiverlandWars.hsm). Mine 58 above shipped maximum 24 (All Things Unequal.hsm). Mine 65 above shipped maximum 24 (Athendore.hsm). Mine 73 above shipped maximum 24 (Legends Of Hectoraze v2.hsm). Mine 75 above shipped maximum 24 (The Green Azaranor.hsm). Mine 79 above shipped maximum 24 (Altar of the Godsv2.1.hsm). Mine 80 above shipped maximum 24 (World of Paradise.hsm). Mine 89 above shipped maximum 24 (After the Great Falls.hsm). Mine 90 above shipped maximum 24 (serpentis.hsm). Mine 97 above shipped maximum 24 (Land of Merhal v1.2.hsm). PowerNode 16 above shipped maximum 13 (Banned.hsm, Cults and Keepers.hsm). PowerNode 17 above shipped maximum 13 (All Things Unequal.hsm). PowerNode 21 above shipped maximum 13 (A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm). PowerNode 22 above shipped maximum 13 (TheRiverlandWars.hsm). PowerNode 29 above shipped maximum 13 (An Uneasy Silence.hsm). PowerNode 33 above shipped maximum 13 (Coming of the Dread Lord.hsm). PowerNode 37 above shipped maximum 13 (World of Paradise.hsm). PowerNode 41 above shipped maximum 13 (Forge Of War (v.1.02).hsm). PowerNode 46 above shipped maximum 13 (Land of Merhal v1.2.hsm). PowerNode 49 above shipped maximum 13 (Legends Of Hectoraze v2.hsm). PowerNode 50 above shipped maximum 13 (serpentis.hsm). PowerNode 55 above shipped maximum 13 (After the Great Falls.hsm). PowerNode 60 above shipped maximum 13 (Altar of the Godsv2.1.hsm). PowerNode 82 above shipped maximum 13 (Athendore.hsm). PowerNode 85 above shipped maximum 13 (The Green Azaranor.hsm). WaterNode 10 above shipped maximum 6 (Athendore.hsm). WaterNode 12 above shipped maximum 6 (serpentis.hsm). WaterNode 7 above shipped maximum 6 (Land of Merhal v1.2.hsm). WaterNode 8 above shipped maximum 6 (The Green Azaranor.hsm). WaterNode 9 above shipped maximum 6 (After the Great Falls.hsm, Coming of the Dread Lord.hsm). cities 103 above shipped maximum 80 (Cults and Keepers.hsm). cities 118 above shipped maximum 80 (Legends Of Hectoraze v2.hsm). cities 124 above shipped maximum 80 (Forge Of War (v.1.02).hsm). cities 126 above shipped maximum 80 (Banned.hsm). cities 131 above shipped maximum 80 (Altar of the Godsv2.1.hsm, The Green Azaranor.hsm). cities 134 above shipped maximum 80 (An Uneasy Silence.hsm). cities 138 above shipped maximum 80 (Coming of the Dread Lord.hsm). cities 144 above shipped maximum 80 (TheRiverlandWars.hsm). cities 156 above shipped maximum 80 (serpentis.hsm). cities 163 above shipped maximum 80 (Land of Merhal v1.2.hsm). cities 181 above shipped maximum 80 (World of Paradise.hsm). cities 196 above shipped maximum 80 (After the Great Falls.hsm). cities 199 above shipped maximum 80 (Athendore.hsm). cities 99 above shipped maximum 80 (All Things Unequal.hsm). resources 102 above shipped maximum 53 (Forge Of War (v.1.02).hsm). resources 118 above shipped maximum 53 (All Things Unequal.hsm). resources 120 above shipped maximum 53 (An Uneasy Silence.hsm). resources 140 above shipped maximum 53 (World of Paradise.hsm). resources 150 above shipped maximum 53 (Altar of the Godsv2.1.hsm). resources 168 above shipped maximum 53 (Legends Of Hectoraze v2.hsm). resources 193 above shipped maximum 53 (After the Great Falls.hsm). resources 197 above shipped maximum 53 (Land of Merhal v1.2.hsm). resources 220 above shipped maximum 53 (Athendore.hsm). resources 256 above shipped maximum 53 (Coming of the Dread Lord.hsm). resources 273 above shipped maximum 53 (serpentis.hsm). resources 360 above shipped maximum 53 (The Green Azaranor.hsm). resources 78 above shipped maximum 53 (Cults and Keepers.hsm). resources 86 above shipped maximum 53 (Banned.hsm). resources 90 above shipped maximum 53 (A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm). resources 92 above shipped maximum 53 (TheRiverlandWars.hsm).
- Army and ArmyHexSprite counts differ: A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm (0 Army, 151 ArmyHexSprite), After the Great Falls.hsm (0 Army, 102 ArmyHexSprite), All Things Unequal.hsm (0 Army, 257 ArmyHexSprite), Altar of the Godsv2.1.hsm (0 Army, 72 ArmyHexSprite), An Uneasy Silence.hsm (0 Army, 97 ArmyHexSprite), Athendore.hsm (0 Army, 492 ArmyHexSprite), Banned.hsm (0 Army, 134 ArmyHexSprite), Coming of the Dread Lord.hsm (0 Army, 426 ArmyHexSprite), Cults and Keepers.hsm (0 Army, 39 ArmyHexSprite), Forge Of War (v.1.02).hsm (0 Army, 87 ArmyHexSprite), Land of Merhal v1.2.hsm (0 Army, 112 ArmyHexSprite), Legends Of Hectoraze v2.hsm (0 Army, 250 ArmyHexSprite), The Green Azaranor.hsm (0 Army, 112 ArmyHexSprite), TheRiverlandWars.hsm (0 Army, 12 ArmyHexSprite), World of Paradise.hsm (0 Army, 455 ArmyHexSprite), serpentis.hsm (0 Army, 249 ArmyHexSprite).

## Shipped baseline

- Maps: 23.
- Maximum cities: 80. Maximum armies: 0. Maximum resources: 53.
- Maximum width: 127. Maximum height: 127. Maximum levels: 3. Maximum area: 16129.
- Terrain: level -1 Desert, Grass, Snow, Steppe, Wasteland. level 1 Dirt. level 2 Dirt.
- Structures: level -1 AirNode, AltarOfDeath, AltarOfFire, AltarOfIce, AltarOfLife, AltarOfLightning, AltarOfPestilence, Arena, BloodShrine, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, Farm, FireNode, LifeNode, MagicSanctuary, Mine, MonsterLair, PowerNode, Pyramid, ReflectingPool, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 1 AirNode, Arena, BloodShrine, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, FireNode, LifeNode, MagicSanctuary, Mine, MonsterLair, PowerNode, ReflectingPool, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 2 BuildersGuild, Cave, City, Crypt, FireNode, Mine, PowerNode, Sign, Teleport.
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex.

## Maps

### A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm

- Size: 96 by 96, 3 levels, area 9216.
- Cities: 71.
- Armies: 0. ArmyHexSprite: 151.
- Resources: 90. AirNode 3, DeathNode 4, EarthNode 3, FireNode 3, LifeNode 4, ManaCrystals 12, Mine 35, PowerNode 21, WaterNode 5.
- Terrain: level -1 Desert, Dirt (not in the shipped maps), Grass, Snow, Steppe. level 1 Desert (not in the shipped maps), Dirt, Grass (not in the shipped maps), Snow (not in the shipped maps), Steppe (not in the shipped maps). level 2 Dirt.
- Structures: level -1 AirNode, AltarOfPestilence, BloodShrine, BuildersGuild, Cave, City, Crypt, Dungeon, EarthNode, Farm, FireNode, LifeNode, Mine, MonsterLair, PowerNode, Ruin, Shipyard, Sign, SpringOfLife, Tower, WaterNode. level 1 AirNode, BuildersGuild, Cave, City, Crypt, DeathNode, EarthNode, FireNode, LifeNode, Mine, MonsterLair, PowerNode, Ruin, Sign, Teleport, Tower, WaterNode, WizardsTower. level 2 BuildersGuild, Cave, City, DeathNode (not in the shipped maps), Mine, Sign.
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex.
- Object kinds absent from the shipped maps: FlagMessageEvent.
- Above the shipped maximum: resources 90 above shipped maximum 53. LifeNode 4 above shipped maximum 3. Mine 35 above shipped maximum 24. PowerNode 21 above shipped maximum 13.
- Notes: A MapLevel has no HexLevel.

### After the Great Falls.hsm

- Size: 127 by 127, 3 levels, area 16129.
- Cities: 196.
- Armies: 0. ArmyHexSprite: 102.
- Resources: 193. AirNode 6, DeathNode 5, EarthNode 9, FireNode 7, LifeNode 2, ManaCrystals 11, Mine 89, PowerNode 55, WaterNode 9.
- Terrain: level -1 Desert, Grass, Snow, Steppe, Wasteland. level 1 Dirt. level 2 Dirt.
- Structures: level -1 AirNode, AltarOfDeath, AltarOfIce, AltarOfLightning, AltarOfPestilence, Arena, BloodShrine, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, Farm, FireNode, LifeNode, MagicSanctuary, Mine, MonsterLair, PowerNode, Pyramid, ReflectingPool, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 1 AirNode, Arena, BloodShrine, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, FireNode, Mine, MonsterLair, PowerNode, ReflectingPool, Ruin, Shipyard, Teleport, Tower, WaterNode, WizardsTower. level 2 BloodShrine (not in the shipped maps), Cave, City, Crypt, DeathNode (not in the shipped maps), Dungeon (not in the shipped maps), FireNode, Mine, PowerNode, Ruin (not in the shipped maps), Teleport, Tower (not in the shipped maps), WizardsTower (not in the shipped maps).
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex.
- Object kinds absent from the shipped maps: DurationAbilityData, FlagMessageEvent, ItemHexSprite, UnitEnchantment, UnitEnchantmentAbilityData.
- Above the shipped maximum: cities 196 above shipped maximum 80. resources 193 above shipped maximum 53. AirNode 6 above shipped maximum 5. DeathNode 5 above shipped maximum 4. EarthNode 9 above shipped maximum 3. FireNode 7 above shipped maximum 4. Mine 89 above shipped maximum 24. PowerNode 55 above shipped maximum 13. WaterNode 9 above shipped maximum 6.
- Notes: A MapLevel has no HexLevel.

### All Things Unequal.hsm

- Size: 127 by 127, 3 levels, area 16129.
- Cities: 99.
- Armies: 0. ArmyHexSprite: 257.
- Resources: 118. AirNode 3, DeathNode 4, EarthNode 2, FireNode 4, LifeNode 2, ManaCrystals 23, Mine 58, PowerNode 17, WaterNode 5.
- Terrain: level -1 Desert, Grass, Snow, Steppe, Wasteland. level 1 Dirt. level 2 Dirt.
- Structures: level -1 AirNode, AltarOfDeath, AltarOfFire, AltarOfIce, AltarOfLife, AltarOfLightning, AltarOfPestilence, BloodShrine, BuildersGuild, Cave, City, DeathNode, Dungeon, EarthNode, Farm, FireNode, LifeNode, MagicSanctuary, Mine, MonsterLair, PowerNode, Pyramid, ReflectingPool, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 1 AirNode, BloodShrine, BuildersGuild, Cave, City, DeathNode, FireNode, MagicSanctuary, Mine, PowerNode, Shipyard, Sign, Teleport, Tower, WaterNode. level 2 Arena (not in the shipped maps), BloodShrine (not in the shipped maps), BuildersGuild, Cave, City, Crypt, DeathNode (not in the shipped maps), FireNode, Mine, PowerNode, Shipyard (not in the shipped maps), Sign, Teleport, Tower (not in the shipped maps).
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex.
- Object kinds absent from the shipped maps: DurationAbilityData, FlagMessageEvent, ItemHexSprite.
- Above the shipped maximum: cities 99 above shipped maximum 80. resources 118 above shipped maximum 53. ManaCrystals 23 above shipped maximum 13. Mine 58 above shipped maximum 24. PowerNode 17 above shipped maximum 13.
- Notes: A MapLevel has no HexLevel.

### Altar of the Godsv2.1.hsm

- Size: 96 by 96, 3 levels, area 9216.
- Cities: 131.
- Armies: 0. ArmyHexSprite: 72.
- Resources: 150. AirNode 1, DeathNode 2, EarthNode 2, FireNode 1, LifeNode 1, ManaCrystals 2, Mine 79, PowerNode 60, WaterNode 2.
- Terrain: level -1 Desert, Grass, Snow, Steppe. level 1 Dirt, Grass (not in the shipped maps), Steppe (not in the shipped maps), Wasteland (not in the shipped maps). level 2 Dirt, Grass (not in the shipped maps), Steppe (not in the shipped maps), Wasteland (not in the shipped maps).
- Structures: level -1 AirNode, AltarOfFire, AltarOfIce, AltarOfLife, AltarOfLightning, AltarOfPestilence, BuildersGuild, Cave, City, Crypt, Dungeon, EarthNode, Farm, Mine, MonsterLair, PowerNode, Pyramid, ReflectingPool, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 1 AltarOfLightning (not in the shipped maps), AltarOfPestilence (not in the shipped maps), BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, Farm (not in the shipped maps), FireNode, Mine, MonsterLair, PowerNode, ReflectingPool, Ruin, Shipyard, Sign, SpringOfLife, Tower, WizardsTower. level 2 AltarOfLightning (not in the shipped maps), BloodShrine (not in the shipped maps), BuildersGuild, Cave, City, Crypt, Dungeon (not in the shipped maps), Farm (not in the shipped maps), LifeNode (not in the shipped maps), Mine, MonsterLair (not in the shipped maps), PowerNode, ReflectingPool (not in the shipped maps), Ruin (not in the shipped maps), Shipyard (not in the shipped maps), Sign, SpringOfLife (not in the shipped maps), Tower (not in the shipped maps), WizardsTower (not in the shipped maps).
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex.
- Object kinds absent from the shipped maps: DurationAbilityData, FlagMessageEvent.
- Above the shipped maximum: cities 131 above shipped maximum 80. resources 150 above shipped maximum 53. Mine 79 above shipped maximum 24. PowerNode 60 above shipped maximum 13.
- Notes: A MapLevel has no HexLevel.

### An Uneasy Silence.hsm

- Size: 127 by 127, 3 levels, area 16129.
- Cities: 134.
- Armies: 0. ArmyHexSprite: 97.
- Resources: 120. AirNode 4, DeathNode 4, EarthNode 4, FireNode 8, LifeNode 4, ManaCrystals 13, Mine 48, PowerNode 29, WaterNode 6.
- Terrain: level -1 Desert, Grass, Snow, Steppe, Wasteland. level 1 Dirt. level 2 Dirt, Grass (not in the shipped maps), Snow (not in the shipped maps), Wasteland (not in the shipped maps).
- Structures: level -1 AirNode, AltarOfDeath, AltarOfFire, AltarOfIce, AltarOfLife, AltarOfLightning, AltarOfPestilence, Arena, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, Farm, FireNode, LifeNode, MagicSanctuary, Mine, MonsterLair, PowerNode, Pyramid, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 1 BloodShrine, BuildersGuild, Cave, City, Crypt, Dungeon, EarthNode, FireNode, Mine, MonsterLair, PowerNode, Ruin, Shipyard, Sign, WaterNode, WizardsTower. level 2 BuildersGuild, Cave, City, Crypt, Dungeon (not in the shipped maps), FireNode, Mine, MonsterLair (not in the shipped maps), PowerNode, Ruin (not in the shipped maps), Sign, Teleport, Tower (not in the shipped maps), WizardsTower (not in the shipped maps).
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex.
- Object kinds absent from the shipped maps: ItemHexSprite, OverlayObject.
- Above the shipped maximum: cities 134 above shipped maximum 80. resources 120 above shipped maximum 53. EarthNode 4 above shipped maximum 3. FireNode 8 above shipped maximum 4. LifeNode 4 above shipped maximum 3. Mine 48 above shipped maximum 24. PowerNode 29 above shipped maximum 13.
- Notes: A MapLevel has no HexLevel.

### Athendore.hsm

- Size: 127 by 127, 3 levels, area 16129.
- Cities: 199.
- Armies: 0. ArmyHexSprite: 492.
- Resources: 220. AirNode 7, DeathNode 6, EarthNode 7, FireNode 9, LifeNode 4, ManaCrystals 30, Mine 65, PowerNode 82, WaterNode 10.
- Terrain: level -1 Desert, Grass, Steppe, Wasteland. level 1 Desert (not in the shipped maps), Dirt, Grass (not in the shipped maps), Steppe (not in the shipped maps), Wasteland (not in the shipped maps). level 2 Desert (not in the shipped maps), Dirt, Grass (not in the shipped maps), Snow (not in the shipped maps), Steppe (not in the shipped maps), Wasteland (not in the shipped maps).
- Structures: level -1 AirNode, AltarOfFire, AltarOfLife, AltarOfLightning, Arena, BloodShrine, BuildersGuild, Cave, City, Crypt, Dungeon, EarthNode, Farm, FireNode, LifeNode, Mine, MonsterLair, PowerNode, Pyramid, ReflectingPool, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 1 AirNode, AltarOfFire (not in the shipped maps), AltarOfLife (not in the shipped maps), AltarOfLightning (not in the shipped maps), AltarOfPestilence (not in the shipped maps), BloodShrine, BuildersGuild, Cave, City, Crypt, Dungeon, EarthNode, Farm (not in the shipped maps), FireNode, MagicSanctuary, Mine, MonsterLair, PowerNode, Pyramid (not in the shipped maps), ReflectingPool, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 2 AirNode (not in the shipped maps), AltarOfFire (not in the shipped maps), AltarOfLightning (not in the shipped maps), AltarOfPestilence (not in the shipped maps), BloodShrine (not in the shipped maps), BuildersGuild, Cave, City, Crypt, DeathNode (not in the shipped maps), Dungeon (not in the shipped maps), EarthNode (not in the shipped maps), Farm (not in the shipped maps), FireNode, LifeNode (not in the shipped maps), MagicSanctuary (not in the shipped maps), Mine, MonsterLair (not in the shipped maps), PowerNode, Pyramid (not in the shipped maps), ReflectingPool (not in the shipped maps), Ruin (not in the shipped maps), Shipyard (not in the shipped maps), Sign, SpringOfLife (not in the shipped maps), Teleport, Tower (not in the shipped maps), WaterNode (not in the shipped maps), WizardsTower (not in the shipped maps).
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex, WaterHex (not in the shipped maps).
- Object kinds absent from the shipped maps: DurationAbilityData, FlagMessageEvent, ItemHexSprite, OverlayObject.
- Above the shipped maximum: cities 199 above shipped maximum 80. resources 220 above shipped maximum 53. AirNode 7 above shipped maximum 5. DeathNode 6 above shipped maximum 4. EarthNode 7 above shipped maximum 3. FireNode 9 above shipped maximum 4. LifeNode 4 above shipped maximum 3. ManaCrystals 30 above shipped maximum 13. Mine 65 above shipped maximum 24. PowerNode 82 above shipped maximum 13. WaterNode 10 above shipped maximum 6.
- Notes: A MapLevel has no HexLevel.

### Banned.hsm

- Size: 96 by 96, 3 levels, area 9216.
- Cities: 126.
- Armies: 0. ArmyHexSprite: 134.
- Resources: 86. AirNode 2, DeathNode 1, EarthNode 2, FireNode 1, LifeNode 2, ManaCrystals 27, Mine 32, PowerNode 16, WaterNode 3.
- Terrain: level -1 Desert, Grass, Snow, Steppe. level 1 Dirt. level 2 Dirt.
- Structures: level -1 AirNode, AltarOfFire, AltarOfIce, AltarOfLife, AltarOfLightning, AltarOfPestilence, BuildersGuild, Cave, City, Crypt, Dungeon, EarthNode, Farm, LifeNode, MagicSanctuary, Mine, MonsterLair, PowerNode, Pyramid, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 1 AirNode, BloodShrine, BuildersGuild, Cave, City, Crypt, Dungeon, FireNode, Mine, MonsterLair, PowerNode, Ruin, Teleport, Tower, WizardsTower. level 2 BloodShrine (not in the shipped maps), BuildersGuild, Cave, City, Crypt, DeathNode (not in the shipped maps), Dungeon (not in the shipped maps), EarthNode (not in the shipped maps), Mine, MonsterLair (not in the shipped maps), PowerNode, Ruin (not in the shipped maps), Shipyard (not in the shipped maps), Teleport, Tower (not in the shipped maps), WaterNode (not in the shipped maps), WizardsTower (not in the shipped maps).
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex.
- Object kinds absent from the shipped maps: ItemHexSprite.
- Above the shipped maximum: cities 126 above shipped maximum 80. resources 86 above shipped maximum 53. ManaCrystals 27 above shipped maximum 13. Mine 32 above shipped maximum 24. PowerNode 16 above shipped maximum 13.
- Notes: A MapLevel has no HexLevel.

### Coming of the Dread Lord.hsm

- Size: 127 by 127, 3 levels, area 16129.
- Cities: 138.
- Armies: 0. ArmyHexSprite: 426.
- Resources: 256. AirNode 7, DeathNode 12, EarthNode 8, FireNode 10, LifeNode 6, ManaCrystals 32, Mine 139, PowerNode 33, WaterNode 9.
- Terrain: level -1 Desert, Grass, Snow, Steppe, Wasteland. level 1 Dirt. level 2 Dirt.
- Structures: level -1 AirNode, AltarOfDeath, AltarOfFire, AltarOfIce, AltarOfLife, AltarOfLightning, AltarOfPestilence, BloodShrine, BuildersGuild, Cave, City, DeathNode, Dungeon, EarthNode, Farm, FireNode, LifeNode, Mine, MonsterLair, PowerNode, ReflectingPool, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 1 AirNode, BloodShrine, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, FireNode, LifeNode, MagicSanctuary, Mine, MonsterLair, PowerNode, ReflectingPool, Shipyard, Sign, Teleport, Tower, WaterNode, WizardsTower. level 2 AirNode (not in the shipped maps), BloodShrine (not in the shipped maps), BuildersGuild, Cave, City, Crypt, DeathNode (not in the shipped maps), Dungeon (not in the shipped maps), EarthNode (not in the shipped maps), FireNode, LifeNode (not in the shipped maps), MagicSanctuary (not in the shipped maps), Mine, PowerNode, Ruin (not in the shipped maps), Sign, SpringOfLife (not in the shipped maps), Teleport, Tower (not in the shipped maps), WaterNode (not in the shipped maps), WizardsTower (not in the shipped maps).
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex.
- Object kinds absent from the shipped maps: FlagMessageEvent, ItemHexSprite.
- Above the shipped maximum: cities 138 above shipped maximum 80. resources 256 above shipped maximum 53. AirNode 7 above shipped maximum 5. DeathNode 12 above shipped maximum 4. EarthNode 8 above shipped maximum 3. FireNode 10 above shipped maximum 4. LifeNode 6 above shipped maximum 3. ManaCrystals 32 above shipped maximum 13. Mine 139 above shipped maximum 24. PowerNode 33 above shipped maximum 13. WaterNode 9 above shipped maximum 6.
- Notes: A MapLevel has no HexLevel.

### Cults and Keepers.hsm

- Size: 127 by 127, 3 levels, area 16129.
- Cities: 103.
- Armies: 0. ArmyHexSprite: 39.
- Resources: 78. AirNode 3, DeathNode 5, EarthNode 3, FireNode 6, LifeNode 5, ManaCrystals 5, Mine 32, PowerNode 16, WaterNode 3.
- Terrain: level -1 Desert, Grass, Snow, Steppe, Wasteland.
- Structures: level -1 AirNode, AltarOfFire, AltarOfIce, AltarOfLightning, AltarOfPestilence, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, Farm, FireNode, LifeNode, MagicSanctuary, Mine, MonsterLair, PowerNode, Pyramid, ReflectingPool, Ruin, Shipyard, Tower, WaterNode, WizardsTower. level 1 Cave, Crypt, FireNode.
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex.
- Object kinds absent from the shipped maps: OverlayObject.
- Above the shipped maximum: cities 103 above shipped maximum 80. resources 78 above shipped maximum 53. DeathNode 5 above shipped maximum 4. FireNode 6 above shipped maximum 4. LifeNode 5 above shipped maximum 3. Mine 32 above shipped maximum 24. PowerNode 16 above shipped maximum 13.
- Notes: A MapLevel has no HexLevel.

### Forge Of War (v.1.02).hsm

- Size: 127 by 127, 3 levels, area 16129.
- Cities: 124.
- Armies: 0. ArmyHexSprite: 87.
- Resources: 102. AirNode 2, DeathNode 2, EarthNode 2, FireNode 4, LifeNode 2, ManaCrystals 6, Mine 41, PowerNode 41, WaterNode 2.
- Terrain: level -1 Desert, Grass, Snow, Steppe, Wasteland. level 1 Dirt. level 2 Dirt.
- Structures: level -1 AirNode, AltarOfDeath, AltarOfIce, AltarOfLife, AltarOfLightning, AltarOfPestilence, Arena, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, Farm, FireNode, LifeNode, Mine, MonsterLair, PowerNode, Pyramid, Ruin, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 1 BloodShrine, BuildersGuild, Cave, City, Crypt, Dungeon, EarthNode, FireNode, Mine, MonsterLair, PowerNode, Ruin, Sign, Teleport, Tower, WaterNode, WizardsTower. level 2 City, Crypt, DeathNode (not in the shipped maps), Dungeon (not in the shipped maps), FireNode, Mine, Sign, Teleport, WizardsTower (not in the shipped maps).
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex.
- Object kinds absent from the shipped maps: none.
- Above the shipped maximum: cities 124 above shipped maximum 80. resources 102 above shipped maximum 53. Mine 41 above shipped maximum 24. PowerNode 41 above shipped maximum 13.
- Notes: A MapLevel has no HexLevel.

### Land of Merhal v1.2.hsm

- Size: 127 by 127, 3 levels, area 16129.
- Cities: 163.
- Armies: 0. ArmyHexSprite: 112.
- Resources: 197. AirNode 6, DeathNode 5, EarthNode 6, FireNode 4, LifeNode 5, ManaCrystals 21, Mine 97, PowerNode 46, WaterNode 7.
- Terrain: level -1 Desert, Grass, Steppe, Wasteland. level 1 Dirt. level 2 Dirt, Grass (not in the shipped maps), Steppe (not in the shipped maps).
- Structures: level -1 AirNode, AltarOfDeath, AltarOfFire, AltarOfLife, AltarOfLightning, AltarOfPestilence, Arena, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, Farm, FireNode, LifeNode, Mine, MonsterLair, PowerNode, Pyramid, ReflectingPool, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 1 AirNode, Arena, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, Mine, MonsterLair, PowerNode, ReflectingPool, Ruin, Shipyard, Sign, Teleport, Tower, WaterNode, WizardsTower. level 2 AirNode (not in the shipped maps), Arena (not in the shipped maps), BloodShrine (not in the shipped maps), BuildersGuild, Cave, City, Crypt, DeathNode (not in the shipped maps), Dungeon (not in the shipped maps), EarthNode (not in the shipped maps), FireNode, LifeNode (not in the shipped maps), Mine, MonsterLair (not in the shipped maps), PowerNode, ReflectingPool (not in the shipped maps), Ruin (not in the shipped maps), Sign, SpringOfLife (not in the shipped maps), Teleport, Tower (not in the shipped maps), WizardsTower (not in the shipped maps).
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex.
- Object kinds absent from the shipped maps: FlagMessageEvent.
- Above the shipped maximum: cities 163 above shipped maximum 80. resources 197 above shipped maximum 53. AirNode 6 above shipped maximum 5. DeathNode 5 above shipped maximum 4. EarthNode 6 above shipped maximum 3. LifeNode 5 above shipped maximum 3. ManaCrystals 21 above shipped maximum 13. Mine 97 above shipped maximum 24. PowerNode 46 above shipped maximum 13. WaterNode 7 above shipped maximum 6.
- Notes: A MapLevel has no HexLevel.

### Legends Of Hectoraze v2.hsm

- Size: 127 by 127, 3 levels, area 16129.
- Cities: 118.
- Armies: 0. ArmyHexSprite: 250.
- Resources: 168. AirNode 6, DeathNode 4, EarthNode 6, FireNode 5, LifeNode 5, ManaCrystals 14, Mine 73, PowerNode 49, WaterNode 6.
- Terrain: level -1 Desert, Grass, Snow, Steppe, Wasteland. level 1 Dirt, Grass (not in the shipped maps). level 2 Desert (not in the shipped maps), Dirt, Grass (not in the shipped maps), Snow (not in the shipped maps), Steppe (not in the shipped maps), Wasteland (not in the shipped maps).
- Structures: level -1 AirNode, AltarOfDeath, AltarOfFire, AltarOfLife, AltarOfLightning, AltarOfPestilence, Arena, BloodShrine, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, Farm, FireNode, LifeNode, MagicSanctuary, Mine, MonsterLair, PowerNode, Pyramid, ReflectingPool, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 1 Arena, BloodShrine, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, FireNode, LifeNode, Mine, MonsterLair, PowerNode, ReflectingPool, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 2 AirNode (not in the shipped maps), AltarOfDeath (not in the shipped maps), AltarOfFire (not in the shipped maps), AltarOfIce (not in the shipped maps), AltarOfLightning (not in the shipped maps), AltarOfPestilence (not in the shipped maps), Arena (not in the shipped maps), BloodShrine (not in the shipped maps), BuildersGuild, Cave, City, Crypt, DeathNode (not in the shipped maps), Dungeon (not in the shipped maps), EarthNode (not in the shipped maps), Farm (not in the shipped maps), FireNode, LifeNode (not in the shipped maps), MagicSanctuary (not in the shipped maps), Mine, MonsterLair (not in the shipped maps), PowerNode, Pyramid (not in the shipped maps), ReflectingPool (not in the shipped maps), Ruin (not in the shipped maps), Shipyard (not in the shipped maps), Sign, SpringOfLife (not in the shipped maps), Teleport, Tower (not in the shipped maps), WaterNode (not in the shipped maps), WizardsTower (not in the shipped maps).
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex, WaterHex (not in the shipped maps).
- Object kinds absent from the shipped maps: DurationAbilityData, FlagMessageEvent, ItemHexSprite, OverlayObject.
- Above the shipped maximum: cities 118 above shipped maximum 80. resources 168 above shipped maximum 53. AirNode 6 above shipped maximum 5. EarthNode 6 above shipped maximum 3. FireNode 5 above shipped maximum 4. LifeNode 5 above shipped maximum 3. ManaCrystals 14 above shipped maximum 13. Mine 73 above shipped maximum 24. PowerNode 49 above shipped maximum 13.
- Notes: A MapLevel has no HexLevel.

### The Green Azaranor.hsm

- Size: 127 by 127, 3 levels, area 16129.
- Cities: 131.
- Armies: 0. ArmyHexSprite: 112.
- Resources: 360. AirNode 6, DeathNode 4, EarthNode 3, FireNode 3, LifeNode 8, ManaCrystals 168, Mine 75, PowerNode 85, WaterNode 8.
- Terrain: level -1 Desert, Grass, Snow, Steppe. level 1 Desert (not in the shipped maps), Dirt, Grass (not in the shipped maps), Snow (not in the shipped maps), Steppe (not in the shipped maps). level 2 Grass (not in the shipped maps), Steppe (not in the shipped maps), Wasteland (not in the shipped maps).
- Structures: level -1 AirNode, AltarOfLife, BloodShrine, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, Farm, FireNode, LifeNode, Mine, MonsterLair, PowerNode, Pyramid, ReflectingPool, Ruin, Shipyard, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 1 AirNode, AltarOfFire (not in the shipped maps), AltarOfLightning (not in the shipped maps), Arena, BloodShrine, BuildersGuild, Cave, City, Crypt, Dungeon, Farm (not in the shipped maps), LifeNode, Mine, MonsterLair, PowerNode, Pyramid (not in the shipped maps), ReflectingPool, Ruin, Sign, SpringOfLife, Teleport, Tower, WizardsTower. level 2 AltarOfFire (not in the shipped maps), AltarOfLightning (not in the shipped maps), BloodShrine (not in the shipped maps), BuildersGuild, Cave, City, Crypt, DeathNode (not in the shipped maps), Farm (not in the shipped maps), FireNode, MagicSanctuary (not in the shipped maps), Mine, MonsterLair (not in the shipped maps), PowerNode, Ruin (not in the shipped maps), SpringOfLife (not in the shipped maps), Teleport, Tower (not in the shipped maps), WizardsTower (not in the shipped maps).
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex, WaterHex (not in the shipped maps). level 2 BorderHex.
- Object kinds absent from the shipped maps: none.
- Above the shipped maximum: cities 131 above shipped maximum 80. resources 360 above shipped maximum 53. AirNode 6 above shipped maximum 5. LifeNode 8 above shipped maximum 3. ManaCrystals 168 above shipped maximum 13. Mine 75 above shipped maximum 24. PowerNode 85 above shipped maximum 13. WaterNode 8 above shipped maximum 6.
- Notes: A MapLevel has no HexLevel.

### TheRiverlandWars.hsm

- Size: 127 by 127, 1 levels, area 16129.
- Cities: 144.
- Armies: 0. ArmyHexSprite: 12.
- Resources: 92. AirNode 1, DeathNode 3, EarthNode 3, FireNode 3, LifeNode 3, ManaCrystals 2, Mine 51, PowerNode 22, WaterNode 4.
- Terrain: level -1 Desert, Grass, Snow, Steppe, Wasteland.
- Structures: level -1 AirNode, AltarOfDeath, AltarOfFire, AltarOfIce, AltarOfLife, AltarOfLightning, AltarOfPestilence, Arena, BloodShrine, BuildersGuild, City, Crypt, DeathNode, Dungeon, EarthNode, Farm, FireNode, LifeNode, Mine, MonsterLair, PowerNode, Pyramid, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower.
- WaterHex and BorderHex: level -1 BorderHex, WaterHex.
- Object kinds absent from the shipped maps: none.
- Above the shipped maximum: cities 144 above shipped maximum 80. resources 92 above shipped maximum 53. Mine 51 above shipped maximum 24. PowerNode 22 above shipped maximum 13.
- Notes: A MapLevel has no HexLevel.

### World of Paradise.hsm

- Size: 127 by 127, 3 levels, area 16129.
- Cities: 181.
- Armies: 0. ArmyHexSprite: 455.
- Resources: 140. AirNode 3, DeathNode 4, EarthNode 4, FireNode 3, LifeNode 4, ManaCrystals 2, Mine 80, PowerNode 37, WaterNode 3.
- Terrain: level -1 Desert, Dirt (not in the shipped maps), Grass, Snow, Steppe, Wasteland. level 1 Desert (not in the shipped maps), Dirt, Grass (not in the shipped maps), Snow (not in the shipped maps), Wasteland (not in the shipped maps). level 2 Dirt, Grass (not in the shipped maps), Snow (not in the shipped maps), Wasteland (not in the shipped maps).
- Structures: level -1 AirNode, AltarOfDeath, AltarOfFire, AltarOfLife, AltarOfLightning, Arena, BloodShrine, BuildersGuild, Cave, City, Crypt, Dungeon, EarthNode, Farm, FireNode, LifeNode, MagicSanctuary, Mine, MonsterLair, PowerNode, Pyramid, Ruin, Shipyard, Sign, SpringOfLife, Tower, WaterNode, WizardsTower. level 1 AirNode, Arena, BloodShrine, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, FireNode, MagicSanctuary, Mine, MonsterLair, PowerNode, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 2 AltarOfDeath (not in the shipped maps), BloodShrine (not in the shipped maps), BuildersGuild, Cave, City, Crypt, DeathNode (not in the shipped maps), Dungeon (not in the shipped maps), LifeNode (not in the shipped maps), Mine, MonsterLair (not in the shipped maps), ReflectingPool (not in the shipped maps), Shipyard (not in the shipped maps), Sign, SpringOfLife (not in the shipped maps), Teleport, Tower (not in the shipped maps), WizardsTower (not in the shipped maps).
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex.
- Object kinds absent from the shipped maps: DurationAbilityData, FlagMessageEvent, ItemHexSprite, OverlayObject, UnitEnchantment, UnitEnchantmentAbilityData.
- Above the shipped maximum: cities 181 above shipped maximum 80. resources 140 above shipped maximum 53. EarthNode 4 above shipped maximum 3. LifeNode 4 above shipped maximum 3. Mine 80 above shipped maximum 24. PowerNode 37 above shipped maximum 13.
- Notes: A MapLevel has no HexLevel.

### serpentis.hsm

- Size: 127 by 127, 3 levels, area 16129.
- Cities: 156.
- Armies: 0. ArmyHexSprite: 249.
- Resources: 273. AirNode 6, DeathNode 6, EarthNode 15, FireNode 11, LifeNode 8, ManaCrystals 75, Mine 90, PowerNode 50, WaterNode 12.
- Terrain: level -1 Desert, Grass, Snow, Steppe, Wasteland. level 1 Dirt. level 2 Dirt.
- Structures: level -1 AirNode, AltarOfDeath, AltarOfFire, AltarOfIce, AltarOfLife, AltarOfLightning, AltarOfPestilence, Arena, BloodShrine, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, Farm, FireNode, LifeNode, MagicSanctuary, Mine, MonsterLair, PowerNode, Pyramid, ReflectingPool, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode, WizardsTower. level 1 Arena, BloodShrine, BuildersGuild, Cave, City, Crypt, DeathNode, Dungeon, EarthNode, FireNode, LifeNode, Mine, MonsterLair, PowerNode, ReflectingPool, Ruin, Shipyard, Sign, SpringOfLife, Teleport, Tower, WaterNode. level 2 BuildersGuild, Cave, City, DeathNode (not in the shipped maps), Dungeon (not in the shipped maps), EarthNode (not in the shipped maps), FireNode, Mine, MonsterLair (not in the shipped maps), PowerNode, ReflectingPool (not in the shipped maps), Ruin (not in the shipped maps), Shipyard (not in the shipped maps), Sign, SpringOfLife (not in the shipped maps), Teleport, Tower (not in the shipped maps), WaterNode (not in the shipped maps), WizardsTower (not in the shipped maps).
- WaterHex and BorderHex: level -1 BorderHex, WaterHex. level 1 BorderHex. level 2 BorderHex.
- Object kinds absent from the shipped maps: DurationAbilityData, FlagMessageEvent, ItemHexSprite.
- Above the shipped maximum: cities 156 above shipped maximum 80. resources 273 above shipped maximum 53. AirNode 6 above shipped maximum 5. DeathNode 6 above shipped maximum 4. EarthNode 15 above shipped maximum 3. FireNode 11 above shipped maximum 4. LifeNode 8 above shipped maximum 3. ManaCrystals 75 above shipped maximum 13. Mine 90 above shipped maximum 24. PowerNode 50 above shipped maximum 13. WaterNode 12 above shipped maximum 6.
- Notes: A MapLevel has no HexLevel.

