# Changelog

## 1.2.1 - 2026-12-27

- Improved compatibility with Chatter 2.14+. These versions have no `<` `>` filter of their own and take the text from the game,
  so the mod no longer looks for that filter or logs a false warning about it. Chatter up to 2.13.0 works as before.

## 1.2.0

- Ordinary messages containing `?` and `:` (e.g. `test:what?`, links) are sent literally.

## 1.1.0

- Added the commands `;shrug` (sends `¯\_(ツ)_/¯`) and `;kiss` (hearts above you and nearby players).

## 1.0.0

- A message is treated as a command only when `/` or `;` is its first character.
- `<` and `>` are shown literally in chat.
