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
