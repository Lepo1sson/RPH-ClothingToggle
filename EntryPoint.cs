using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Rage;
using Rage.Attributes;
using Rage.Native;
using RAGENativeUI;
using RAGENativeUI.Elements;
using RAGENativeUI.PauseMenu;

[assembly: Plugin("Outfit Toggler", Description = "Allows you to toggle between EUP clothing | Made by Debugg#8770.", Author = "Debugg")]
namespace outfitToggler
{
    public static class EntryPoint
    {
        #region Variables
        private static MenuPool _pool;
        private static UIMenu _mainMenu;
        private static Keys _keyBinding;
        private static Keys _modifierKey;
        // Indexed by the clothing action ID used in MenuItemMap.
        private static readonly Dictionary<int, Keys> _quickKeys = new();
        private static bool _isToggle;
        private static bool _enableQuickKey;
        private static bool _useModifierKey;
        private const int FaceAction = 18;

        // Lookup maps (loaded from XML)
        private static OutfitMappingsData _mappings = new();

        private struct ComponentToggleState
        {
            public (int Draw, int Texture, int Palette) Original;
            public (int Draw, int Texture, int Palette) Off;
        }

        private static (int Draw, int Texture, int OffDrawable)? _lastHat, _lastGlasses, _lastEar;
        private static (int Draw, int Texture, int OffDrawable)? _lastWatch, _lastBracelet, _lastVisor;

        private static ComponentToggleState? _lastMask, _lastBag, _lastBags, _lastHair, _lastNeck, _lastVest;
        private static ComponentToggleState? _lastShoes, _lastPants, _lastGloves, _lastJackets, _lastShirt;
        private static ComponentToggleState? _lastUndershirt, _lastDecals, _lastFace, _lastArms;
        private static bool _shirtRemovedUndershirt, _shirtRemovedDecals;

        // Maps menu item text to a clothing slot ID
        private static readonly Dictionary<string, int> MenuItemMap = new()
        {
            { "Hair",     1  },
            { "Bag",      2  },
            { "Glasses",  3  },
            { "Ear",      4  },
            { "Necklace", 5  },
            { "Bracelet", 6  },
            { "Watch",    7  },
            { "Vest",     8  },
            { "Mask",     9  },
            { "Shoes",    10 },
            { "Hat",      11 },
            { "Gloves",   12 },
            { "Pants",    13 },
            { "Shirt",    14 },
            { "Visor",    15 },
            { "Jacket",   16 },
            { "Bag O/C",  17 },
            { "Face",     FaceAction },
            { "Arms",     19 },
            { "Undershirt", 20 },
            { "Decals",   21 },
        };
        // Keep the original setting names for existing user configurations.
        private static readonly Dictionary<int, string> QuickKeySettings = new()
        {
            { 1,  "toggHair" },
            { 2,  "toggBag" },
            { 3,  "toggGlasses" },
            { 4,  "toggEar" },
            { 5,  "toggNecklace" },
            { 6,  "toggBracelet" },
            { 7,  "toggWatch" },
            { 8,  "toggVest" },
            { 9,  "toggMask" },
            { 10, "toggShoes" },
            { 11, "toggHat" },
            { 12, "toggGloves" },
            { 13, "toggPants" },
            { 14, "toggShirt" },
            { 15, "toggVisor" },
            { 16, "toggJacket" },
            { 17, "toggBagOpenClose" },
            { FaceAction, "toggFace" },
            { 19, "toggArms" },
            { 20, "toggUndershirt" },
            { 21, "toggDecals" }
        };

        // The original quick keys remain usable even if their INI entries are missing.
        private static readonly Dictionary<int, string> DefaultQuickKeys = new()
        {
            { 3,  "V" },
            { 11, "H" },
            { 12, "G" },
            { 15, "U" }
        };
        #endregion

        #region Initialisation
        private static InitializationFile InitialiseFile()
        {
            var ini = new InitializationFile("Plugins/outfitSettings.ini");
            ini.Create();
            return ini;
        }

        private static void LoadKeybindings()
        {
            var ini = InitialiseFile();
            var kc = new KeysConverter();

            _isToggle       = ini.ReadBoolean("Keybindings", "ToggleKey",       true);
            _enableQuickKey = ini.ReadBoolean("Keybindings", "EnableQuickKey",  true);
            _useModifierKey = ini.ReadBoolean("Keybindings", "UseModifierKey",  false);

            _keyBinding  = ParseKey(kc, ini.ReadString("Keybindings", "openMenuBinding", "F6"));
            _modifierKey = ParseKey(kc, ini.ReadString("Keybindings", "ModifierKey", "LShiftKey"));

            foreach (var setting in QuickKeySettings)
            {
                string defaultKey = DefaultQuickKeys.TryGetValue(setting.Key, out string existingKey)
                    ? existingKey
                    : "None";
                if (setting.Key >= FaceAction && !ini.DoesKeyExist("Keybindings", setting.Value))
                    ini.Write("Keybindings", setting.Value, defaultKey);

                _quickKeys[setting.Key] = ParseKey(kc, ini.ReadString("Keybindings", setting.Value, defaultKey));
            }
        }

        private static Keys ParseKey(KeysConverter kc, string value)
        {
            try
            {
                return (Keys)kc.ConvertFromString(value)!;
            }
            catch
            {
                return Keys.None;
            }
        }

        private static void LoadMappings()
        {
            const string mappingsPath = "Plugins/outfitMappings.xml";

            try
            {
                _mappings = OutfitMappingsLoader.Load(mappingsPath);
            }
            catch (Exception ex)
            {
                _mappings = new OutfitMappingsData();
                Notify($"~r~Outfit mapping XML load failed: {ex.Message}");
            }
        }
        #endregion

        #region Entry point
        public static void Main()
        {
            LoadKeybindings();
            LoadMappings();
            BuildMenu();
            GameFiber.StartNew(ProcessMenus);
        }

        private static void BuildMenu()
        {
            _pool      = new MenuPool();
            _mainMenu  = new UIMenu("Outfit Menu", "Select an option to toggle it.");

            foreach (var label in MenuItemMap.Keys)
            {
                _mainMenu.AddItem(new UIMenuItem(label));
            }

            _mainMenu.OnItemSelect += (_, item, _) =>
            {
                if (MenuItemMap.TryGetValue(item.Text, out int id))
                    SwitchClothing(id);
                else
                    Game.DisplayNotification("An error occurred???");
            };

            _pool.Add(_mainMenu);
        }
        #endregion

        #region Helpers
        private static bool IsMpPed()
        {
            uint model = GetPedModel();
            return model == GetHash("mp_f_freemode_01") || model == GetHash("mp_m_freemode_01");
        }

        private static bool IsFemale() =>
            GetPedModel() == GetHash("mp_f_freemode_01");

        private static uint GetPedModel() =>
            NativeFunction.Natives.GetEntityModel<uint>(Game.LocalPlayer.Character);

        private static uint GetHash(string name) =>
            NativeFunction.Natives.GetHashKey<uint>(name);

        private static void PlayAnim(string dict, string anim, int flags, int duration)
        {
            var ped = Game.LocalPlayer.Character;
            ped.Tasks.PlayAnimation(dict, anim, 3.0f, (AnimationFlags)flags);
            GameFiber.Wait(duration);
            ped.Tasks.ClearSecondary();
        }

        private static void Notify(string msg) => Game.DisplayNotification(msg);

        private static void NothingToToggle() =>
            Notify("You dont appear to have anything to toggle.");
        #endregion

        #region Toggle helpers

        private static bool ToggleProp(int propSlot, OutfitComponentMappings mappings,
            ref (int Draw, int Texture, int OffDrawable)? previous, int? fallback = -1)
        {
            var ped = Game.LocalPlayer.Character;
            int current = NativeFunction.Natives.GetPedPropIndex<int>(ped, propSlot);

            if (previous.HasValue && current == previous.Value.OffDrawable)
            {
                var (draw, texture, _) = previous.Value;
                NativeFunction.Natives.SetPedPropIndex(ped, propSlot, draw, texture, true);
                previous = null;
                return true;
            }

            int? offDrawable = mappings.GetOffDrawable(IsFemale(), current, fallback);
            if (current < 0 || !offDrawable.HasValue || current == offDrawable.Value)
            {
                NothingToToggle();
                return false;
            }

            int currentTexture = NativeFunction.Natives.GetPedPropTextureIndex<int>(ped, propSlot);
            if (offDrawable.Value < 0)
                NativeFunction.Natives.ClearPedProp(ped, propSlot);
            else
                NativeFunction.Natives.SetPedPropIndex(ped, propSlot, offDrawable.Value, currentTexture, true);

            previous = (current, currentTexture, offDrawable.Value);
            return true;
        }

        private static bool ChangeComponent(Ped ped, int component, OutfitComponentMappings mappings,
            ref ComponentToggleState? previous, int? fallback = null, bool? remove = null,
            bool preserveTexture = false)
        {
            ped.GetVariation(component, out int draw, out int texture);
            int palette = NativeFunction.Natives.GetPedPaletteVariation<int>(ped, component);
            int? offDrawable = mappings.GetOffDrawable(IsFemale(), draw, fallback);
            bool isRemoved = previous.HasValue
                ? (draw, texture, palette) == previous.Value.Off
                : draw == offDrawable && texture == 0 && palette == 0;

            if (remove == isRemoved)
                return false;

            if (isRemoved)
            {
                var saved = previous;
                previous = null;
                if (!saved.HasValue)
                    return false;

                var (savedDraw, savedTexture, savedPalette) = saved.Value.Original;
                if (!NativeFunction.Natives.IsPedComponentVariationValid<bool>(ped, component, savedDraw, savedTexture))
                    return false;

                NativeFunction.Natives.SetPedComponentVariation(ped, component, savedDraw, savedTexture, savedPalette);
                return true;
            }

            if (draw < 0 || !offDrawable.HasValue || offDrawable.Value < -1)
                return false;

            if (offDrawable.Value == -1)
            {
                // Legacy Gloves mappings can pass -1 to RAGE's component setter.
                ped.SetVariation(component, -1, 0);
            }
            else
            {
                int offTexture = preserveTexture ? texture : 0;
                if (preserveTexture &&
                    !NativeFunction.Natives.IsPedComponentVariationValid<bool>(ped, component, offDrawable.Value, offTexture))
                    offTexture = 0;

                if (!NativeFunction.Natives.IsPedComponentVariationValid<bool>(ped, component, offDrawable.Value, offTexture))
                    return false;

                NativeFunction.Natives.SetPedComponentVariation(ped, component, offDrawable.Value, offTexture, 0);
            }

            ped.GetVariation(component, out int appliedDraw, out int appliedTexture);
            int appliedPalette = NativeFunction.Natives.GetPedPaletteVariation<int>(ped, component);
            if ((draw, texture, palette) == (appliedDraw, appliedTexture, appliedPalette))
                return false;

            previous = new ComponentToggleState
            {
                Original = (draw, texture, palette),
                Off = (appliedDraw, appliedTexture, appliedPalette)
            };
            return true;
        }

        private static bool ToggleComponent(int component, OutfitComponentMappings mappings,
            ref ComponentToggleState? previous, int? fallback = null, bool preserveTexture = false)
        {
            if (ChangeComponent(Game.LocalPlayer.Character, component, mappings, ref previous, fallback,
                preserveTexture: preserveTexture))
                return true;

            NothingToToggle();
            return false;
        }

        // Shirt restores only the layers it removed that haven't been toggled separately.
        private static bool ToggleShirt()
        {
            var ped = Game.LocalPlayer.Character;
            if (!ToggleComponent(11, _mappings.Shirt, ref _lastShirt))
                return false;

            if (_lastShirt.HasValue)
            {
                _shirtRemovedUndershirt = ChangeComponent(ped, 8, _mappings.Undershirt, ref _lastUndershirt, remove: true);
                _shirtRemovedDecals = ChangeComponent(ped, 10, _mappings.Decals, ref _lastDecals, 0, remove: true);
            }
            else
            {
                if (_shirtRemovedUndershirt)
                    ChangeComponent(ped, 8, _mappings.Undershirt, ref _lastUndershirt, remove: false);
                if (_shirtRemovedDecals)
                    ChangeComponent(ped, 10, _mappings.Decals, ref _lastDecals, 0, remove: false);
                _shirtRemovedUndershirt = _shirtRemovedDecals = false;
            }

            return true;
        }

        #endregion

        #region SwitchClothing dispatcher
        private static void SwitchClothing(int id)
        {
            switch (id)
            {
                case 1:  // Hair
                    if (ToggleComponent(2, _mappings.Hair, ref _lastHair, preserveTexture: true))
                        PlayAnim("clothingtie", "check_out_a", 51, 2000);
                    break;

                case 2:  // Bag (on/off)
                    if (ToggleComponent(5, _mappings.Bag, ref _lastBag, 0))
                        PlayAnim("clothingtie", "try_tie_negative_a", 51, 1600);
                    break;

                case 3:  // Glasses
                    int? glassesFallback = _mappings.Glasses.Male.Count == 0 && _mappings.Glasses.Female.Count == 0
                        ? -1
                        : (int?)null;
                    if (ToggleProp(1, _mappings.Glasses, ref _lastGlasses, glassesFallback))
                        PlayAnim("clothingspecs", "take_off", 51, 1400);
                    break;

                case 4:  // Ear
                    if (ToggleProp(2, _mappings.Ear, ref _lastEar))
                        PlayAnim("mp_cp_stolen_tut", "b_think", 51, 900);
                    break;

                case 5:  // Necklace
                    if (ToggleComponent(7, _mappings.Necklace, ref _lastNeck, 0))
                        PlayAnim("clothingtie", "try_tie_positive_a", 51, 2100);
                    break;

                case 6:  // Bracelet
                    if (ToggleProp(7, _mappings.Bracelet, ref _lastBracelet))
                        PlayAnim("nmt_3_rcm-10", "cs_nigel_dual-10", 51, 1200);
                    break;

                case 7:  // Watch
                    if (ToggleProp(6, _mappings.Watch, ref _lastWatch))
                        PlayAnim("nmt_3_rcm-10", "cs_nigel_dual-10", 51, 1200);
                    break;

                case 8:  // Vest
                    if (ToggleComponent(9, _mappings.Vest, ref _lastVest, 0))
                        PlayAnim("clothingtie", "try_tie_negative_a", 51, 1200);
                    break;

                case 9:  // Mask
                    if (ToggleComponent(1, _mappings.Mask, ref _lastMask, 0))
                        PlayAnim("anim@heists@ornate_bank@grab_cash", "intro", 51, 800);
                    break;

                case 10: // Shoes
                    if (ToggleComponent(6, _mappings.Shoes, ref _lastShoes))
                        PlayAnim("random@domestic", "pickup_low", 0, 1200);
                    break;

                case 11: // Hat
                    if (ToggleProp(0, _mappings.Hat, ref _lastHat))
                        PlayAnim("mp_masks@standard_car@ds@", "put_on_mask", 51, 600);
                    break;

                case 12: // Gloves
                    if (ToggleComponent(3, _mappings.Gloves, ref _lastGloves))
                        PlayAnim("nmt_3_rcm-10", "cs_nigel_dual-10", 51, 1200);
                    break;

                case 13: // Pants
                    if (ToggleComponent(4, _mappings.Pants, ref _lastPants))
                        PlayAnim("re@construction", "out_of_breath", 51, 1300);
                    break;

                case 14: // Shirt
                    if (ToggleShirt())
                        PlayAnim("clothingtie", "try_tie_negative_a", 51, 1200);
                    break;

                case 15: // Visor (prop slot 0)
                    if (ToggleProp(0, _mappings.Visor, ref _lastVisor, fallback: null))
                        PlayAnim("mp_masks@standard_car@ds@", "put_on_mask", 51, 600);
                    break;

                case 16: // Jacket
                    if (ToggleComponent(11, _mappings.Jackets, ref _lastJackets))
                        PlayAnim("missmic4", "michael_tux_fidget", 51, 1500);
                    break;

                case 17: // Bag open/close
                    if (ToggleComponent(5, _mappings.Bags, ref _lastBags))
                        PlayAnim("anim@heists@ornate_bank@grab_cash", "intro", 51, 1600);
                    break;

                case FaceAction: // Face
                    ToggleComponent(0, _mappings.Face, ref _lastFace, 0);
                    break;

                case 19: // Arms
                    ToggleComponent(3, _mappings.Arms, ref _lastArms, 0);
                    break;

                case 20: // Undershirt
                    if (ToggleComponent(8, _mappings.Undershirt, ref _lastUndershirt))
                        _shirtRemovedUndershirt = false;
                    break;

                case 21: // Decals
                    if (ToggleComponent(10, _mappings.Decals, ref _lastDecals, 0))
                        _shirtRemovedDecals = false;
                    break;

                default:
                    Notify("The fuck have you done?");
                    break;
            }
        }
        #endregion

        #region Menu processor
        private static void ProcessMenus()
        {
            while (true)
            {
                GameFiber.Yield();
                _pool.ProcessMenus();

                if (!UIMenu.IsAnyMenuVisible && _enableQuickKey)
                {
                    bool modifierSatisfied = !_useModifierKey ||
                        Game.GetKeyboardState().IsDown(_modifierKey);

                    if (modifierSatisfied)
                    {
                        foreach (var setting in QuickKeySettings)
                        {
                            Keys key = _quickKeys[setting.Key];
                            if (key != Keys.None && Game.IsKeyDown(key))
                                SwitchClothing(setting.Key);
                        }
                    }
                }

                bool menuKeyPressed = _isToggle
                    ? Game.IsKeyDown(_keyBinding)
                    : Game.IsKeyDownRightNow(_keyBinding);

                if (!UIMenu.IsAnyMenuVisible && !TabView.IsAnyPauseMenuVisible && menuKeyPressed)
                {
                    if (IsMpPed())
                    {
                        _mainMenu.Visible = true;
                        _mainMenu.MouseControlsEnabled = false;
                    }
                    else
                    {
                        Notify("~r~~h~Error~h~~s~: Switch to a MP ped to open this menu!!");
                    }
                }
                else if (!_isToggle && !Game.IsKeyDownRightNow(_keyBinding))
                {
                    _mainMenu.Visible = false;
                }
            }
            // ReSharper disable once FunctionNeverReturns
        }
        #endregion
    }
}
