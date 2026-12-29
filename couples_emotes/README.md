# Couples Emotes

**Emotes made for two.** Valheim lets you wave, dance and sit by the fire, but always alone. With this mod you and someone close to you
can hug after a hard-won boss fight, steal a kiss on the longship pier or lie down side by side and watch the sky.

Stand face to face, press **H**, pick an emote. Both characters move smoothly into place and the moment begins.

## Features

- **Seven emotes for two**, from a quick hug to resting your head on your partner's lap.
- **A wheel that feels like part of the game**, just like Valheim's own emote wheel, with mouse and gamepad.
- **A free camera** during an emote: fly around and frame the perfect screenshot.
- **Hearts** when you kiss, of course, or whenever you type `;kiss` in chat.
- **Little gestures from chat:** blow a kiss, shoot Cupid's arrow, send a flower, or let rose petals and fireflies surround you.
- **14 languages**, chosen automatically from your game settings.

## The emotes

| Emote | What happens | Lasts |
|---|---|---|
| Hug | You stand close with your arms around each other | 6 seconds |
| Kiss | A kiss, with hearts above you | 4 seconds |
| Lying side by side | You both lie on your backs, next to each other, holding hands | until you move |
| Cuddling on the side | You lie on your sides, facing each other, in each other's arms | until you move |
| Lying in a T shape | Your partner rests their head on your belly, your hand is on their hair | until you move |
| Head on the lap | You sit, your partner lies with their head on your lap | until you move |
| Face to face | Your partner lies down, you sit on their lap facing them | until you move |

"You" is the player who picks the emote.

## How to use it

1. Stand close to the other player, facing each other.
2. Press **H** and pick an emote. It starts for both of you at once, without an invitation to accept.
3. Move, jump or attack to end it. Either of you can do that at any time.

**Free camera:** press **Left Alt** during an emote. Fly with WASD, Space and Ctrl to go up and down, mouse wheel to change the speed,
Left Shift to go faster. Press Left Alt again to return. The emote goes on in the meantime.

## Chat commands

Type them in chat with `;` in front. `/` works too, except for `/blowkiss`, which is the game's own emote. You can keep walking, nobody has to stand face to face, and every player with the mod sees
the effect.

| Command | What happens |
|---|---|
| `;kiss` | Hearts fly above you and everyone within 1.5 m of you |
| `;blowkiss` | A heart flies to the player you look at and bursts into small hearts above their head |
| `;cupid` | Cupid's pink arrow flies to the player you look at, and hearts burst above you both. It does not hurt. |
| `;flower` | A flower flies to the player you look at and floats above their head for a moment |
| `;petals` | Rose petals fall on you and everyone within 5 m |
| `;fireflies` | Fireflies rise slowly around you and everyone within 5 m. Prettiest at night. |

For `;blowkiss`, `;cupid` and `;flower` point the middle of the screen at a player up to 15 m away. If nobody is there, the heart, arrow
or flower flies ahead and fades away.

## Installation

**Both players need the mod**, preferably in the same version. The server does not need it.

- **With a mod manager:** install it from Thunderstore.
- **By hand:** install [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/), download the mod from
  Nexus Mods or [GitHub Releases](https://github.com/bascioTOja/valheim-bascio-mods/releases) and put `CouplesEmotes.dll` in
  `Valheim\BepInEx\plugins\CouplesEmotes`.

## Settings

Change them in game with Configuration Manager (F1), or in `BepInEx\config\bascio.valheim.couplesemotes.cfg`.

| Setting | Default | What it changes |
|---|---|---|
| `WheelKey` | `H` | Key that opens the wheel |
| `WheelFontSize` | `24` | Size of the text on the wheel |
| `MaxDistance` | `1.5` | How close you have to stand, in metres |
| `HugDuration` | `6` | Length of a hug in seconds, 0 = until you move |
| `KissDuration` | `4` | Length of a kiss in seconds |
| `ShowLabelAboveHead` | `true` | Briefly show the emote's name above the head |
| `EnableKiss` | `true` | Turns the `;kiss` command on or off |
| `ShowKissHearts` | `true` | Show the hearts from `;kiss`, yours and other players' |
| `KissRadius` | `1.5` | Who else gets hearts from `;kiss`: players this close to you, in metres |
| `KissHeartsSeconds` | `2.5` | How long the hearts from `;kiss` keep appearing, in seconds |
| `EnableEffects` | `true` | Turns `;blowkiss`, `;cupid`, `;flower`, `;petals` and `;fireflies` on or off |
| `ShowEffects` | `true` | Show these effects, yours and other players' |
| `EffectRange` | `15` | How far `;blowkiss`, `;cupid` and `;flower` fly, in metres |
| `EffectRadius` | `5` | Who else gets `;petals` and `;fireflies`: players this close to you, in metres |
| `PetalsSeconds` | `8` | About how long `;petals` lasts, in seconds |
| `FirefliesSeconds` | `12` | About how long `;fireflies` lasts, in seconds |
| `FreeLookKey` | `LeftAlt` | Key for the free camera |
| `FreeCamMaxDistance` | `40` | How far the free camera can fly, in metres, 0 = no limit |

## Languages

English, Polish, French, German, Spanish, Brazilian Portuguese, Italian, Russian, Ukrainian, Turkish, Japanese, Korean, Simplified
Chinese and Traditional Chinese. With any other game language the mod uses English.

Something sounds odd in your language? [Let me know](https://github.com/bascioTOja/valheim-bascio-mods/issues), corrections are welcome.

## Good to know

- The poses are made for flat ground. On a slope or a bump they may not line up perfectly, and a hand or foot may sink into the ground.
- An emote will not start in water or with a wall between you.

---

[Changelog](https://github.com/bascioTOja/valheim-bascio-mods/blob/main/couples_emotes/CHANGELOG.md) |
[Technical notes](https://github.com/bascioTOja/valheim-bascio-mods/blob/main/couples_emotes/DEVELOPMENT.md) |
[More mods](https://github.com/bascioTOja/valheim-bascio-mods)

Made with the help of AI (Claude).
