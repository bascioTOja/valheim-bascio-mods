using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using Valheim.UI;

namespace CouplesEmotes
{
    /// <summary>
    /// The couples emote wheel. It is a page of Valheim's own radial menu (the one behind the emote key),
    /// so it looks and behaves like vanilla: same background, cursor, centre title, mouse/gamepad handling.
    /// Elements are vanilla EmoteElement instances with the icon hidden and a text label added.
    /// </summary>
    public class CoupleWheel : ScriptableObject, IRadialConfig
    {
        internal static CoupleWheel Instance;
        internal static bool PendingOpen;

        public string LocalizedName => "Emotki dla par";
        public Sprite Sprite => null;

        public void InitRadialConfig(RadialBase radial)
        {
            var list = new List<RadialMenuElement>();
            foreach (var def in EmoteRegistry.All)
            {
                var d = def;
                EmoteElement el = UnityEngine.Object.Instantiate(RadialData.SO.EmoteElement);
                el.Name = d.Label;
                el.Interact = () => { SessionManager.TryStart(d); return true; };
                el.CloseOnInteract = () => true;
                if (el.m_icon != null) el.m_icon.gameObject.SetActive(false);
                AddLabel(el, d.WheelText);
                list.Add(el);
            }
            radial.ConstructRadial(list);
        }

        private static TMP_FontAsset _font;

        private static void AddLabel(RadialMenuElement el, string text)
        {
            if (_font == null)
            {
                var title = Hud.instance?.m_radialMenu?.m_elementInfo?.m_title;
                if (title != null) _font = title.font;
            }
            var go = new GameObject("CE_Label", typeof(RectTransform));
            go.transform.SetParent(el.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(170f, 90f);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) tmp.font = _font;
            tmp.text = text;
            tmp.fontSize = Plugin.WheelFontSize.Value;
            tmp.fontStyle = FontStyles.Bold;
            tmp.enableWordWrapping = true;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(1f, 0.92f, 0.75f, 1f);
            tmp.raycastTarget = false;
            tmp.outlineWidth = 0.2f;
            tmp.outlineColor = new Color32(0, 0, 0, 200);
        }

        internal static bool IsTypingOrInMenu()
        {
            return (Chat.instance != null && Chat.instance.HasFocus()) || Console.IsVisible() || TextInput.IsVisible()
                   || Menu.IsVisible() || InventoryGui.IsVisible() || Minimap.IsOpen() || StoreGui.IsVisible()
                   || Hud.IsPieceSelectionVisible() || (GameCamera.instance != null && GameCamera.InFreeFly());
        }

        internal static void HandleHotkey()
        {
            var player = Player.m_localPlayer;
            if (player == null || Hud.instance == null || Hud.instance.m_radialMenu == null) return;
            if (!ZInput.GetKeyDown(Plugin.WheelKey.Value, true)) return;

            var radial = Hud.instance.m_radialMenu;
            if (Hud.InRadial())
            {
                // Pressing the key again closes our wheel (vanilla wheels are left alone).
                if (radial.CurrentConfig is CoupleWheel) radial.QueuedClose();
                return;
            }
            if (IsTypingOrInMenu()) return;
            if (SessionManager.LocalInSession)
            {
                player.Message(MessageHud.MessageType.Center, "Jesteś już w emotce - rusz się, aby ją przerwać");
                return;
            }
            OpenWheel();
        }

        internal static void OpenWheel()
        {
            var radial = Hud.instance.m_radialMenu;
            if (Instance == null) Instance = CreateInstance<CoupleWheel>();
            PendingOpen = true;
            radial.CanOpen = true;
            // Go through the vanilla entry config so the radial runs its full setup (settings, controls, animation);
            // the prefix below then swaps in our page.
            radial.Open(Hud.instance.m_config, null);
            PendingOpen = false;
        }

        [HarmonyPatch(typeof(OpenRadialConfig), nameof(OpenRadialConfig.InitRadialConfig))]
        private static class OpenRadialConfig_InitRadialConfig_Patch
        {
            private static bool Prefix(RadialBase radial)
            {
                if (!PendingOpen || Instance == null) return true;
                PendingOpen = false;
                radial.OnInteractionDelay = PlayerController.SetTakeInputDelay;
                radial.ShouldAnimateIn = true;
                radial.Open(Instance, null);
                return false;
            }
        }
    }
}
