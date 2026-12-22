# Test data

The files here are inputs for the tests. They are not part of a game installation.

## What test data holds

Saves and custom maps of the original game are allowed as test data. The game's graphics, sound and music, and the original scenario, campaign and tutorial map files, are not stored in this repository. Those files come only from an installed game through `AOW_GAME_ROOT`.

## saves

`saves/` holds four saves of the scenario After the Fall, played on a GOG v1.36 installation. No installer ships them. A developer produces one again by loading that scenario in the original game, playing to the recorded day, and saving under the file name below. The day is the day stored in the save. The file name is the save name. The hashes identify the committed files. Regeneration gives an equivalent save with different bytes.

- `After the Fall.asg` is day 1. SHA-256 `dd7a058bb395f4f9a4dabde2ce94b0bac9dcf460f580cc059ea4b61777c5f95b`.
- `After the Fall 1.asg` is day 3. SHA-256 `d83fc4fe3bb741bb004a09daab1436c710f2d30331c937418117f8c43e5df5df`.
- `After the Fall 2.asg` is day 8. SHA-256 `9667cf0b8b26b9818e4f36c8da1c21af454260ae6fbe5a987c83dbf6a7ae6361`.
- `autosave.asg` is the original game's autosave of that scenario on day 9. SHA-256 `f9e4370096b9fd6f4b6c0b9777ed8230cde07d9ebfacdfb442f13333d89c9a16`.

Tests read these files through the shared accessor `Aow.Rtl.Host.TestData`.

## Play-by-email start

`saves/pbem.asg` is a play-by-email start: two human email seats on day 1, the other players CPU. It was written from an original-game save. SHA-256 `d5a511a70d8e31f5330e943714e29acf6e7c3eefbbd62657e71460d5e67558f7`. Tests read it through `Aow.Rtl.Host.TestData`.

## maps

`maps/` holds sixteen published custom maps. The owner added them to a GOG v1.36 installation's `Scenario/Custom` folder on 2026-12-16. No installer ships them. The issue records that several are richer in resources than the shipped maps, so the AI reaches large armies, many cities and high-level spells within a few turns, and that some place surface terrain on the underground level. The owner reports that the original game loads and plays these maps. The port loads and plays fifteen of them. An Uneasy Silence drops one unit (issue 595). Shipped scenario, campaign and tutorial maps stay out of this folder. `census.md` records what each map uses that the shipped maps do not. A census tool writes that file. Do not edit it by hand. The hashes identify the committed files.

- `A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm`. SHA-256 `5e9b412e0e8859c57bee225746590fa650ff76706ee4dc62ea841d404a14066a`.
- `After the Great Falls.hsm`. SHA-256 `44eab5feafaa6c61428e5d188f3b5e3a3729dba8f9ef962140bf6fcc80e3afcd`.
- `All Things Unequal.hsm`. SHA-256 `fa5b2b46b966cf724c172ef6890984f7f9cc0eccf48f417ed104436a9d5e125c`.
- `Altar of the Godsv2.1.hsm`. SHA-256 `fec613d2e8587db9fba3c33b32d068f506d3e717d7388c6a0a21520c7708838f`.
- `An Uneasy Silence.hsm`. SHA-256 `c9bed24a24d1b5ca9829a8e9269884147853bf2e97f958aee87cad596528de61`.
- `Athendore.hsm`. SHA-256 `98acf6f5966cca6157f88cdfee799942d13aad16c888cc1fd55b5c824d1d7d3d`.
- `Banned.hsm`. SHA-256 `687a635ddb4c0056ac4ed82d3a9ed3125f275b12d36f971e703b0595e672aa60`.
- `Coming of the Dread Lord.hsm`. SHA-256 `0b2e0b5863f1cd1820c39e1a6356cb5f0cef768599b0e20dcdf8018b64976d7d`.
- `Cults and Keepers.hsm`. SHA-256 `3c9d3171cb057d2e2447df192044b53075bd07d965e36defc14cf836af0e847b`.
- `Forge Of War (v.1.02).hsm`. SHA-256 `6cdf64095ee886f03ed57f64114d49a6423a64d8c48f848b1d440ada9591818d`.
- `Land of Merhal v1.2.hsm`. SHA-256 `e47f48bd66f442b03f521624170ec67912dd62270b16103fbf63c7a800d0e9a3`.
- `Legends Of Hectoraze v2.hsm`. SHA-256 `83884615844651e5441dacd21cd803b93c75c05497bf7d2667b789c70e86c1a7`.
- `serpentis.hsm`. SHA-256 `a5c36fe8931a676697cc066d3e64180d3603517a7fece3d2b4fb8eeb19dd1946`.
- `The Green Azaranor.hsm`. SHA-256 `f5b17c3798a1ed18d90b5cac2d15e880e15d91556a8f9b7b21faad2c52911645`.
- `TheRiverlandWars.hsm`. SHA-256 `cf3e8f12e57738979782894dacf82b0ba318e0e38e98317075c87f7f292c2c39`.
- `World of Paradise.hsm`. SHA-256 `9d32882aa9aa1b5d0c012799543f200bf5929d918910f7f99eb8eb27b33cff20`.
