using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

// Read metadata only: these checks need the client's Assembly-CSharp.dll but
// do not load Unity, execute game code, or replace a native build/game test.
string path = args.Length > 0 ? args[0] : "Assembly-CSharp.dll";
using var stream = File.OpenRead(path);
using var pe = new PEReader(stream);
MetadataReader metadata = pe.GetMetadataReader();
var names = new SignatureNames();
var types = metadata.TypeDefinitions.ToDictionary(handle => names.GetTypeFromDefinition(metadata, handle, 0));
int checks = 0;
TypeDefinition Type(string name) => metadata.GetTypeDefinition(types[name]);
void Field(string owner, string name, string expected, bool requirePublic = true)
{
    FieldDefinition field = Type(owner).GetFields().Select(metadata.GetFieldDefinition)
        .Single(value => metadata.GetString(value.Name) == name);
    if ((requirePublic && (field.Attributes & FieldAttributes.Public) == 0) || field.DecodeSignature(names, (object?)null) != expected)
        throw new InvalidOperationException($"Incompatible native field {owner}.{name}");
    checks++;
}
void Method(string owner, string name, string result, params string[] parameters)
{
    bool found = Type(owner).GetMethods().Select(metadata.GetMethodDefinition).Any(method =>
    {
        if (metadata.GetString(method.Name) != name || (method.Attributes & MethodAttributes.Public) == 0) return false;
        var signature = method.DecodeSignature(names, (object?)null);
        return signature.ReturnType == result && signature.ParameterTypes.SequenceEqual(parameters);
    });
    if (!found) throw new InvalidOperationException($"Incompatible native method {owner}.{name}");
    checks++;
}
void InternalMethod(string owner, string name, string result, params string[] parameters)
{
    bool found = Type(owner).GetMethods().Select(metadata.GetMethodDefinition).Any(method =>
    {
        if (metadata.GetString(method.Name) != name) return false;
        var signature = method.DecodeSignature(names, (object?)null);
        return signature.ReturnType == result && signature.ParameterTypes.SequenceEqual(parameters);
    });
    if (!found) throw new InvalidOperationException($"Incompatible native hub method {owner}.{name}");
    checks++;
}
if (args.Contains("--counter-only"))
{
    CheckOwnershipCounter();
    Console.WriteLine($"Native ownership counter API: {checks} checks passed.");
    return;
}
void CheckOwnershipCounter()
{
    Method("CollectionManager", "GetAllCards", "System.Collections.Generic.List`1<CollectibleCard>");
    Method("CollectionManager", "GetOwnedCount", "Int32", "String", "TAG_PREMIUM");
    Method("CollectibleCard", "get_CardId", "String");
    Method("CollectibleCard", "get_PremiumType", "TAG_PREMIUM");
    Method("CollectionCardVisual", "OnDoneCrafting", "Void");
    Method("CollectionCardCount", "GetCount", "Int32");
    Method("CollectionCardCount", "GetTrialCount", "Int32");
    InternalMethod("CollectionCardCount", "UpdateVisibility", "Void");
    foreach (string field in new[] { "m_normalTab", "m_normalBorder", "m_normalWideBorder" })
        Field("CollectionCardCount", field, "UnityEngine.GameObject");
    Field("CollectionCardCount", "m_normalCountText", "UberText");
    foreach (string field in new[] { "m_standardTextColor", "m_wildTextColor" })
        Field("CollectionCardCount", field, "UnityEngine.Color");
    foreach (string field in new[] { "m_standardBorderMaterial", "m_wildBorderMaterial" })
        Field("CollectionCardCount", field, "UnityEngine.Material");
}
InternalMethod("OptionsMenu", "OnNewGraphicsQuality", "Void", "Object", "Object");
// Local deck archives: scope local presentation models to the collection tray.
Field("DeckOptionsMenu", "m_deck", "CollectionDeck", false);
Field("DeckOptionsMenu", "m_deckInfo", "CollectionDeckInfo", false);
Field("CollectionManager", "m_pendingDeckCreate", "CollectionManager/PendingDeckCreateData", false);
Field("DeckTrayDeckListContent", "m_waitingToDeleteDeck", "Boolean", false);
InternalMethod("DeckOptionsMenu", "OnDeleteButtonReleased", "Void", "UIEvent");
InternalMethod("CollectionDeckBoxVisual", "OnDeleteButtonPressed", "Void", "UIEvent");
InternalMethod("DeckTrayDeckListContent", "GetActiveDecks", "System.Collections.Generic.List`1<CollectionDeck>");
InternalMethod("DeckTrayDeckListContent", "UpdateDeckTrayVisuals", "Int32", "Boolean", "TAG_CLASS");
InternalMethod("DeckTrayDeckListContent", "UpdateAllTrays", "Void", "Boolean", "Boolean");
InternalMethod("DeckTrayDeckListContent", "OnDeckBoxVisualRelease", "Void", "TraySection");
InternalMethod("DeckTrayDeckListContent", "OnNewDeckButtonPress", "Void");
InternalMethod("DeckTrayDeckListContent", "OnDeckDeleted", "Void", "CollectionDeck");
InternalMethod("DeckTrayDeckListContent", "DeleteDeckAnimation", "System.Collections.IEnumerator", "Int64", "System.Action");
InternalMethod("DeckTrayDeckListContent", "FireDeckCountChangedEvent", "Void");
Method("DeckTrayDeckListContent", "get_CanDragToReorderDecks", "Boolean");
Method("DeckTrayDeckListContent", "CanShowNewDeckButton", "Boolean");
Method("DeckTrayDeckListContent", "DeleteDeck", "Void", "Int64");
Method("CollectionDeckBoxVisual", "GetCollectionDeck", "CollectionDeck");
InternalMethod("CollectionDeckBoxVisual", "GetActiveFormatElements", "CollectionDeckBoxVisual/FormatElements");
Field("CollectionDeckBoxVisual/FormatElements", "deckSelectSound", "String");
Method("DeckTrayDeckListContent", "HideTraySectionsNotInBounds", "Void", "UnityEngine.Bounds");
Field("DeckTrayDeckListContent", "m_newDeckButtonContainer", "UnityEngine.GameObject");
Field("DeckTrayDeckListContent", "m_newDeckButton", "CollectionDeckTrayButton");
Field("DeckTrayDeckListContent", "m_traySectionStartPos", "UnityEngine.Transform");
InternalMethod("DeckTrayDeckListContent", "RefreshTraySectionPositions", "Void", "Boolean");
InternalMethod("DeckTrayDeckListContent", "UpdateNewDeckButton", "Void", "TraySection");
Field("CollectionDeckTrayButton", "m_buttonText", "UberText");
Field("CollectionDeckTrayButton", "m_isPoppedUp", "Boolean", false);
Method("CollectionDeckTrayButton", "SetIsUsable", "Void", "Boolean");
Method("CollectionDeckTrayButton", "PlayPopUpAnimation", "Void", "CollectionDeckTrayButton/DelOnAnimationFinished", "Object", "System.Nullable`1<Single>");
Method("UIBScrollableItem", "SetCustomActiveState", "Void", "UIBScrollableItem/ActiveStateCallback");
Method("UIBScrollableItem", "GetWorldBounds", "Void", "UnityEngine.Vector3&", "UnityEngine.Vector3&");
InternalMethod("AlertPopup", "UpdateButtons", "Void", "AlertPopup/ResponseDisplay");
InternalMethod("AlertPopup", "UpdateLayout", "Void");
InternalMethod("AlertPopup", "ButtonPress", "Void", "AlertPopup/Response");
Method("AlertPopup", "GetInfo", "AlertPopup/PopupInfo");
Method("NineSliceElement", "GetWorldDimensions", "UnityEngine.Vector2");
Method("NineSliceElement", "SetWidth", "Void", "Single");
Field("CollectionDeck", "m_sideboardManager", "SideboardManager", false);
Method("SideboardManager", "GetOrCreateSideboard", "SideboardDeck", "String", "TAG_PREMIUM", "Boolean");
Method("CollectionDeck", "InsertSlotWithCard", "CollectionDeckSlot", "String", "TAG_PREMIUM", "Int32", "Boolean", "Int32");
Method("CollectionDeck", "CanCardBeAddedAsOwned", "Boolean", "String", "TAG_PREMIUM", "Int32");
Method("CollectionDeck", "AddCard", "Boolean", "String", "TAG_PREMIUM", "Int32", "Boolean", "EntityDef", "DeckRule/RuleType[]");
Method("CollectionDeck", "AddCardToSideboard", "Void", "String", "Int32", "TAG_PREMIUM", "Int32", "Boolean");
Method("CollectionDeck", "GetCardCountAllMatchingSlots", "Int32", "String", "TAG_PREMIUM", "Int32");
Method("CollectionDeck", "GetCardCountAllMatchingSlotsAnyPremiumVariant", "Int32", "String", "TAG_PREMIUM");
Method("CollectionDeckSlot", "GetCountAllVariants", "Int32", "TAG_PREMIUM");
Method("CollectionManager", "GetDeck", "CollectionDeck", "Int64");
Method("CollectionManager", "GetBaseDeck", "CollectionDeck", "Int64");
Method("CollectionManager", "SetEditedDeck", "Void", "CollectionDeck", "Object");
Method("CollectionManager", "DoneEditing", "Void");
Method("CollectionDeck", "SendDeckRenameChange", "Void", "CollectionDeck", "Boolean", "PegasusShared.DeckType", "PegasusShared.DeckSourceType");
Method("CollectionDeckTray", "SaveDeck", "Void", "CollectionDeck", "CollectionDeck/ChangeSource");
Method("CollectionDeckTray", "OnBackOutOfDeckContentsImpl", "Boolean", "Boolean");
Method("Network", "RenameDeck", "Void", "Int64", "String", "Boolean", "PegasusShared.DeckType", "PegasusShared.DeckSourceType");
Method("Network", "DeleteDeck", "Void", "Int64", "PegasusShared.DeckType");
InternalMethod("CollectionManager", "OnDeckCreated", "Void", "NetCache/DeckHeader", "System.Nullable`1<Int32>");
InternalMethod("CollectionManager", "OnDBAction", "Void");
InternalMethod("CollectionManager", "FireDeckContentsEvent", "Void", "Int64");
InternalMethod("CollectionManager", "UpdateFromDeckContents", "Void", "System.Collections.Generic.List`1<PegasusUtil.DeckContents>");
Method("Network", "GetDeckResponse", "Network/DBAction");
Method("Network", "RequestDeckContents", "Void", "Int64[]");
Method("Network", "CreateDeck", "Void", "PegasusShared.DeckType", "String", "Int32", "Boolean", "PegasusShared.FormatType", "Int64",
    "PegasusShared.DeckSourceType", "System.Nullable`1<Int32>", "System.Nullable`1<Int32>", "System.Nullable`1<Int32>&", "String", "Int32");
Method("CollectionDeck", "ClearSideboards", "Void");
Method("CollectionDeck", "SendChanges", "Void", "CollectionDeck/ChangeSource");
if (args.Contains("--archive-only"))
{
    Console.WriteLine($"Native deck archive API: {checks} checks passed.");
    return;
}
CheckOwnershipCounter();
Field("BookPageManager", "m_pageLeftArrowBone", "UnityEngine.GameObject");
// Native deck-image export menu, snapshot and actor readiness APIs.
Field("DeckOptionsMenu", "m_copyPasteDeckButton", "DeckCopyPasteButton", false);
Field("DeckOptionsMenu", "m_buttonPositions", "UnityEngine.Transform[]", false);
Field("DeckOptionsMenu", "m_bottomPositions", "UnityEngine.Transform[]", false);
Field("DeckOptionsMenu", "m_topScales", "Single[]", false);
foreach (string field in new[] { "m_deckHelperButton", "m_deleteButton", "m_retireButton" })
    Field("DeckOptionsMenu", field, "PegUIElement", false);
InternalMethod("DeckOptionsMenu", "UpdateLayout", "Void");
InternalMethod("DeckOptionsMenu", "UpdateButtons", "Void");
InternalMethod("DeckOptionsMenu", "GetButtonCount", "Int32");
Field("DeckCopyPasteButton", "ButtonText", "UberText");
Method("DeckCopyPasteButton", "EnableButton", "Void", "Boolean");
Method("CollectionDeck", "GetSlots", "System.Collections.Generic.List`1<CollectionDeckSlot>");
Method("CollectionDeck", "GetAllSideboards", "System.Collections.Generic.Dictionary`2<String,SideboardDeck>");
Method("CollectionDeckSlot", "GetEntityDef", "EntityDef");
Method("CollectionDeckSlot", "GetCount", "Int32", "TAG_PREMIUM", "Int32");
Method("CollectionDeckSlot", "GetPreferredPremiumVariant", "Void", "TAG_PREMIUM&", "Int32&");
Method("CollectionDeckSlot", "GetUnpreferredPremiumVariant", "Void", "TAG_PREMIUM&", "Int32&");
Method("CollectionDeckTray", "AddCard", "Boolean", "EntityDef", "TAG_PREMIUM", "Int32", "Boolean", "Actor", "DeckRule/RuleType[]");
Method("DeckRuleset", "CanAddToDeck", "Boolean", "EntityDef", "TAG_PREMIUM", "Int32", "CollectionDeck",
    "System.Collections.Generic.List`1<RuleInvalidReason>&", "System.Collections.Generic.List`1<DeckRule>&", "DeckRule/RuleType[]");
Method("CollectionManager", "GetCard", "CollectibleCard", "String", "TAG_PREMIUM", "Int32");
Method("CollectionManager", "GetTrialCardCount", "Int32", "String", "TAG_PREMIUM", "Int32");
Method("CollectibleCard", "get_VariantId", "Int32");
Method("Actor", "GetVariantID", "Int32");
InternalMethod("UIBHighlight", "Awake", "Void");
Method("CraftingManager", "GetCardValue", "NetCache/CardValue", "String", "TAG_PREMIUM", "Int32");
Method("Actor", "get_HasCardDef", "Boolean");
Method("Actor", "get_PortraitTexture", "UnityEngine.Texture");
Method("Actor", "ShareDisposableCardDef", "DefLoader/DisposableCardDef");
Method("Actor", "SetCardDef", "Void", "DefLoader/DisposableCardDef");
Method("Actor", "GetPortraitMaterial", "UnityEngine.Material");
Method("Actor", "SetPortraitMaterial", "Void", "UnityEngine.Material", "Int32");
Method("Actor", "GetPortraitTexture", "UnityEngine.Texture");
Method("CardDef", "GetPortraitTexturePath", "String", "TAG_PREMIUM", "Int32", "Boolean", "Boolean", "TAG_PREMIUM&");
Method("CardDef", "GetPortraitTexture", "Blizzard.T5.AssetManager.AssetHandle`1<UnityEngine.Texture>", "TAG_PREMIUM", "Int32", "Boolean", "Boolean");
Method("CardDef", "GetPortraitMaterialPath", "String", "TAG_PREMIUM", "Int32");
Method("CardDef", "GetPortraitMaterial", "Blizzard.T5.AssetManager.AssetHandle`1<UnityEngine.Material>", "TAG_PREMIUM", "Int32");
Field("ArcaneDustAmount", "m_dustJar", "UnityEngine.GameObject");
Field("ArcaneDustAmount", "m_dustCount", "UberText");
Method("CurrencyFrame", "get_CurrentCurrencyType", "CurrencyType");
Method("CurrencyFrame", "get_CurrencyIconContainer", "UnityEngine.GameObject");
Field("Actor", "m_manaObject", "UnityEngine.GameObject");
Field("Actor", "m_eliteObject", "UnityEngine.GameObject");
Field("Actor", "m_rarityFrameMesh", "UnityEngine.GameObject");
Method("Actor", "GetCostText", "UberText");
Method("Actor", "GhostCardEffect", "Void", "GhostCard/Type", "TAG_PREMIUM", "Boolean");
Field("Actor", "m_ghostCardGameObject", "UnityEngine.GameObject");
Method("GhostCard", "SetGhostType", "Void", "GhostCard/Type");
Method("GhostCard", "SetPremium", "Void", "TAG_PREMIUM");
InternalMethod("GhostCard", "Init", "Void", "Boolean", "Boolean");
InternalMethod("GhostCard", "ApplyGhostMaterials", "Void");
Field("GhostCard", "m_R2T_EffectGhost", "RenderToTexture");
Field("GhostCard", "m_GlowPlane", "UnityEngine.GameObject");
Field("GhostCard", "m_GlowPlaneElite", "UnityEngine.GameObject");
Field("HeroPickerButton", "m_heroClassIcon", "UnityEngine.GameObject");
Field("HeroPickerButton", "m_classLabel", "UberText");
Field("HeroPickerButton", "m_heroClass", "TAG_CLASS");
Field("HeroPickerButton", "CLASS_MATERIALS", "System.Collections.Generic.List`1<UnityEngine.Material>");
InternalMethod("HeroPickerButton", "GetClassIconMaterial", "UnityEngine.Material", "TAG_CLASS");
Field("DeckTrayDeckListContent", "m_deckInfoActorPrefab", "String");
Field("MatchingPopupDisplay", "m_wildVines", "UnityEngine.GameObject");
Field("TransitionPopup", "m_title", "UberText");
Field("CollectionDeckInfo", "m_manaBars", "System.Collections.Generic.List`1<DeckInfoManaBar>");
Field("CollectionDeckInfo", "m_visualRoot", "UnityEngine.GameObject");
Field("CollectionDeckInfo", "m_root", "UnityEngine.GameObject");
Field("CollectionDeckInfo", "m_heroPowerParent", "UnityEngine.GameObject");
Field("CollectionDeckInfo", "m_offClicker", "PegUIElement");
Field("DeckInfoManaBar", "m_barFill", "UnityEngine.GameObject");
Field("DeckInfoManaBar", "m_costText", "UberText");
Field("DeckInfoManaBar", "m_manaCostID", "Int32");
Field("ManaFilterTab", "m_crystal", "ManaCrystal");
Field("ManaFilterTab", "m_costText", "UberText");
Field("ManaCrystal", "gem", "UnityEngine.GameObject");
Method("ManaCrystal", "get_state", "ManaCrystal/State");
Field("StoreSendToBAM", "m_sendToBAMRoot", "UnityEngine.GameObject");
Field("StoreSendToBAM", "m_midSection", "UnityEngine.GameObject");
Field("StoreSendToBAM", "m_headlineText", "UberText");
Field("BookPageManager", "m_pageRightArrowBone", "UnityEngine.GameObject");
Field("CardListPanel", "m_leftArrowNested", "NestedPrefab", false);
Field("CardListPanel", "m_rightArrowNested", "NestedPrefab", false);
Field("DialogManager", "m_typeMapping", "System.Collections.Generic.List`1<DialogManager/DialogTypeMapping>", false);
Field("DialogManager/DialogTypeMapping", "m_type", "DialogManager/DialogType", false);
Field("DialogManager/DialogTypeMapping", "m_prefabName", "String", false);
Field("GameMenu", "m_redButtonMaterial", "UnityEngine.Material");
InternalMethod("ButtonListMenu", "MakeButtonRed", "Void", "UIBButton", "UnityEngine.Material");
InternalMethod("BookPageManager", "TransitionPageWhenReady", "Void", "BookPageManager/PageTransitionType", "Boolean", "BookPageManager/DelOnPageTransitionComplete", "Object");
InternalMethod("CollectionManagerDisplay", "Start", "Void");
Method("SplashScreen", "Get", "SplashScreen");
Method("Actor", "Hide", "Void");
Method("Actor", "Show", "Void");
Method("CraftingManager", "EnterCraftMode", "Void", "Actor", "System.Action");
Method("CraftingManager", "OnCardDisenchanted", "Void", "Network/CardSaleResult");
Method("CraftingManager", "get_IsInitialized", "Boolean");
Field("CraftingManager", "m_pendingServerTransaction", "CraftingPendingTransaction", false);
InternalMethod("DisenchantButton", "OnRelease", "Void");
Method("CraftingManager", "DisenchantButtonPressed", "Void");
Method("CraftingButton", "IsButtonEnabled", "Boolean");
Method("CraftingManager", "IsCardShowing", "Boolean");
Method("CraftingManager", "IsCancelling", "Boolean");
Method("CraftingManager", "GetShownCardInfo", "Boolean", "EntityDef&", "TAG_PREMIUM&", "Int32&");
Method("CraftingManager", "IsPendingTransactionForCard", "Boolean", "String");
Method("CraftingManager", "GetNumOwnedIncludePending", "Int32", "String", "System.Nullable`1<TAG_PREMIUM>", "Int32");
Method("CraftingManager", "GetPendingClientTransaction", "CraftingPendingTransaction");
Method("CraftingManager", "GetPendingServerTransaction", "CraftingPendingTransaction");
Method("CraftingManager", "TryGetCardSellValue", "Boolean", "String", "TAG_PREMIUM", "Int32", "Int32&");
Method("CraftingManager", "AdjustUnCommitedArcaneDustChanges", "Void", "Int32");
Method("CraftingManager", "CancelCraftMode", "Boolean");
Method("Navigation", "get_CanGoBack", "Boolean");
Method("Navigation", "GoBack", "Boolean");
Field("CraftingPendingTransaction", "CardID", "String");
Field("CraftingPendingTransaction", "Premium", "TAG_PREMIUM");
Field("CraftingPendingTransaction", "VariantID", "Int32");
Method("CraftingPendingTransaction", "Add", "Void", "CraftingPendingTransaction/Operation");
Method("CraftingPendingTransaction", "Undo", "CraftingPendingTransaction/Operation");
Method("CraftingPendingTransaction", "GetTransactionAmount", "Int32", "TAG_PREMIUM");
Method("CraftingPendingTransaction", "GetExpectedTransactionCost", "Int32", "String", "Int32");
Method("CraftingPendingTransaction", "GetLastTransactionWasCrafting", "Boolean");
Method("Network", "Get", "Network");
Method("Network", "CraftingTransaction", "Void", "CraftingPendingTransaction", "Int32", "Int32", "Int32", "Int32", "Int32");
Method("CollectionManager", "GetNumCopiesInCollection", "Int32", "String", "TAG_PREMIUM", "Int32");
InternalMethod("CollectionManager", "OnCardSale", "Void");
Field("CollectionManager/CardModification", "variant", "Int32");
Field("TPremiumVariantCombination", "m_premium", "TAG_PREMIUM");
Field("TPremiumVariantCombination", "m_premiumVariantId", "Int32");
Field("CollectionDeckSlot", "m_count", "System.Collections.Generic.Dictionary`2<TPremiumVariantCombination,Int32>", false);
Method("CollectionDeckSlot", "get_PreferredPremium", "TAG_PREMIUM");
Method("CollectionDeckSlot", "get_UnPreferredPremium", "TAG_PREMIUM");
Method("CollectionDeckSlot", "GetPreferredPremiumVariant", "Void", "TAG_PREMIUM&", "Int32&");
Method("CollectionDeckSlot", "GetUnpreferredPremiumVariant", "Void", "TAG_PREMIUM&", "Int32&");
Method("CollectionDraggableCardVisual", "GetSlot", "CollectionDeckSlot");
Method("CollectionDraggableCardVisual", "ChangeActor", "Boolean", "Actor", "CollectionUtils/ViewMode", "TAG_PREMIUM", "Int32");
Method("GameUtils", "GetLegacyCounterpartCardId", "String", "String", "String");
Method("GameStrings", "GetCardSetName", "String", "TAG_CARD_SET");
Method("CollectibleCard", "get_IsCraftable", "Boolean");
Method("CraftingUI", "IsCraftingEventForCardActive", "Boolean", "String", "TAG_PREMIUM", "Int32", "Boolean&");
Method("FixedRewardsMgr", "Get", "FixedRewardsMgr");
Method("FixedRewardsMgr", "CanCraftCard", "Boolean", "String", "TAG_PREMIUM", "Int32");
Method("CollectibleCard", "get_IsNewCollectible", "Boolean");
Field("CollectibleCard", "m_LatestInsertDate", "System.DateTime", false);
Method("CollectibleCardFilter", "GenerateResults", "CollectionManager/FindCardsResult");
Method("CollectibleCardFilter", "FilterSearchText", "Void", "String");
Method("CollectionManagerDisplay", "FilterBySearchText", "Void", "String");
Method("CollectibleDisplay", "IsBookOpened", "Boolean");
Method("CollectibleDisplay", "IsReady", "Boolean");
Field("CollectibleDisplay", "m_isBookCoverLoading", "Boolean", false);
Field("CollectibleDisplay", "m_craftingTray", "CraftingTrayBase", false);
Field("CollectibleDisplay", "m_search", "CollectionSearch", false);
Method("CraftingTrayBase", "IsShown", "Boolean");
Method("CollectionSearch", "IsActive", "Boolean");
Method("CollectionSearch", "GetText", "String");
Method("CollectionSearch", "SetText", "Void", "String");
Method("CollectionManager", "IsFullyLoaded", "Boolean");
Method("CollectionManager", "IsWaitingForBoxTransition", "Boolean");
Method("BookPageManager", "IsFullyLoaded", "Boolean");
Method("BookPageManager", "ArePagesTurning", "Boolean");
Method("CollectiblePageManager", "HideCraftingModeCards", "Void", "BookPageManager/PageTransitionType", "Boolean");
Method("CollectionPageManager", "ShowCraftingModeCards", "Void", "BookPageManager/DelOnPageTransitionComplete", "Object", "Boolean", "Boolean", "Boolean", "Boolean", "Boolean", "Boolean", "Boolean");
Field("BookPageManager", "m_currentPageNum", "Int32", false);
Field("CollectiblePageManager", "m_cardsCollection", "CollectibleCardFilter", false);
Method("CraftingManager", "GetCardValue", "NetCache/CardValue", "String", "TAG_PREMIUM", "Int32");
Method("NetCache/CardValue", "get_OverrideEvent", "EventTimingType");
Method("CollectionManager", "OnCardsModified", "Void", "System.Collections.Generic.List`1<CollectionManager/CardModification>");
Field("CollectionManager/CardModification", "cardID", "String");
Field("CollectionManager/CardModification", "premium", "TAG_PREMIUM");
Field("CollectionManager/CardModification", "count", "Int32");
Field("CollectibleCardFilter", "m_filterOwnedMinimum", "System.Nullable`1<Int32>", false);
Field("CollectibleCardFilter", "m_filterText", "String", false);
Method("CollectionDeck", "GetClass", "TAG_CLASS");
Method("CollectionDeck", "GetClasses", "System.Collections.Generic.List`1<TAG_CLASS>");
Method("CollectionDeck", "GetTouristClasses", "System.Collections.Generic.List`1<TAG_CLASS>");

Field("AdjustBuyingAmount", "m_incrementClickable", "Hearthstone.UI.Clickable", false);
Field("AdjustBuyingAmount", "m_decrementClickable", "Hearthstone.UI.Clickable", false);
Field("AdjustBuyingAmount", "m_buyingAmountText", "UberText", false);
Field("Hearthstone.UI.WidgetInstance", "m_widgetTemplate", "Hearthstone.UI.WeakAssetReference", false);
Field("Hearthstone.UI.WeakAssetReference", "AssetString", "String");
Method("Actor", "GetMeshRenderer", "UnityEngine.MeshRenderer", "Boolean");
Method("SplashScreen", "add_SplashScreenShown", "Void", "System.Action`1<SplashScreen>");
Method("SplashScreen", "remove_SplashScreenShown", "Void", "System.Action`1<SplashScreen>");
Method("DropdownControl", "getMenuShownCallback", "DropdownControl/menuShownCallback");
Field("CheckBox", "m_checkOnSound", "String");
Field("CheckBox", "m_checkOffSound", "String");
Field("DropdownControl", "m_button", "UIBButton");
Field("DropdownControl", "m_selectedItem", "DropdownMenuItem");
Field("DropdownControl", "m_cancelCatcher", "PegUIElement");
Method("DropdownControl", "addItem", "Void", "Object");
Method("DropdownControl", "onUserCancelled", "Void");
Method("DropdownControl", "getItemTextCallback", "DropdownControl/itemTextCallback");
Method("DropdownMenuItem", "GetValue", "Object");
Field("ButtonListMenu", "NORMAL_SCALE", "UnityEngine.Vector3", false);
Field("ButtonListMenu", "m_blocker", "PegUIElement", false);
Field("Actor", "m_cardRuneBanner", "CardRuneBanner");
Field("CollectionCardLock", "m_lockPlate", "UnityEngine.GameObject", false);
Field("CollectionCardLock", "m_bannedRibbon", "UnityEngine.GameObject", false);
Field("CollectionCardLock", "m_lockText", "UberText", false);
Method("CardRuneBanner", "Show", "Void", "RunePattern");
Method("CollectionInputMgr", "GrabCardVisual", "Boolean", "CollectionCardVisual");
Field("CollectionCardVisual", "m_boxColliderCenter", "UnityEngine.Vector3");
Field("CollectionCardVisual", "m_boxColliderSize", "UnityEngine.Vector3");
Field("ButtonListMenuDef", "m_templateButton", "UIBButton");
Field("ButtonListMenuDef", "m_background", "NineSliceElement");
Field("NineSliceElement", "m_middle", "MultiSliceElement/Slice");
Field("MultiSliceElement/Slice", "m_slice", "UnityEngine.GameObject");
Field("StoreQuantityPrompt", "m_root", "UnityEngine.GameObject");
Field("StoreQuantityPrompt", "m_instructionText", "UberText");
Field("StoreQuantityPrompt", "m_clickCatcherClickable", "Hearthstone.UI.Clickable");
Field("SetFilterTray", "m_trayObject", "UnityEngine.GameObject");
Field("SetFilterTray", "m_scroller", "UIBScrollable");
Field("CameraMask", "m_ClipObjects", "UnityEngine.GameObject");
Field("CameraMask", "m_Width", "Single");
Field("CameraMask", "m_Height", "Single");
Field("CameraMask", "m_UpVector", "CameraMask/CAMERA_MASK_UP_VECTOR");
Field("CameraMask", "m_UseCameraFromLayer", "Boolean");
Field("CameraMask", "m_CameraFromLayer", "GameLayer");
Field("CameraMask", "m_CullingMasks", "System.Collections.Generic.List`1<GameLayer>");
Field("CameraMask", "m_RealtimeUpdate", "Boolean");
Field("CameraMask", "RenderEntryPoint", "CustomViewEntryPoint");
Method("CameraMask", "UpdateMask", "Void");
Method("CameraUtils", "FindFirstByLayer", "UnityEngine.Camera", "GameLayer");
Field("NestedPrefab", "m_Prefab", "String");
Field("NestedPrefabPlatformOverride", "m_Prefab", "String_MobileOverride");
Method("CollectionManagerScene", ".ctor", "Void");
Field("UIBScrollable", "m_ScrollTrack", "UnityEngine.BoxCollider");
Field("UIBScrollable", "m_ScrollThumb", "ScrollBarThumb");
Field("UIBScrollable", "m_scrollTrackCover", "UnityEngine.GameObject");
Method("UIBScrollable", "EnableIfNeeded", "Boolean");
Field("UIBHighlight", "m_MouseDownSound", "String");
Field("UIBHighlight", "m_MouseUpSound", "String");
Field("UIBScrollable", "m_ScrollPlane", "UIBScrollable/ScrollDirection");
Method("CollectionManagerDisplay", "CollectionPageContentsChanged", "Void", "System.Collections.Generic.ICollection`1<!!0>",
    "CollectibleDisplay/CollectionActorsReadyCallback", "Object");
Field("CollectionPageManager", "m_deckTemplatePickerPrefab", "String");
Field("DeckTemplatePicker", "m_pickerButtonTpl", "DeckTemplatePickerButton");
Field("DeckTemplatePicker", "m_deckArtMaterial", "UnityEngine.Material");
Field("DeckTemplatePickerButton", "m_deckTexture", "UnityEngine.MeshRenderer");
Field("DeckTemplatePickerButton", "m_packRibbon", "UnityEngine.MeshRenderer");
Method("CollectionPageManager", "ColorForClass", "UnityEngine.Color", "TAG_CLASS");
Method("EntityBase", "GetClasses", "Void", "System.Collections.Generic.IList`1<TAG_CLASS>");
Field("DeckTemplatePickerButton", "m_title", "UberText");
Field("DeckTemplatePickerButton", "m_cardCountTexts", "System.Collections.Generic.List`1<UberText>");
foreach (string field in new[] { "m_selectGlow", "m_runes", "m_incompleteTextRibbon", "m_completeTextRibbon" })
    Field("DeckTemplatePickerButton", field, "UnityEngine.GameObject");
foreach (string field in new[] { "m_packFlap", "m_packInner" }) Field("DeckTemplatePickerButton", field, "UnityEngine.MeshRenderer");
Field("DeckTemplatePickerButton", "m_packCustomMaterial", "UnityEngine.Material");
Method("CollectionPageManager", "GetDeckTemplatePicker", "DeckTemplatePicker");
Method("GameUtils", "GetRelatedCardIds", "System.Collections.Generic.List`1<String>", "EntityDef", "Boolean&");
Method("GameUtils", "GetCounterpartCardIds", "System.Collections.Generic.List`1<String>", "String");
Method("GameUtils", "IsCardValidForFormat", "Boolean", "PegasusShared.FormatType", "EntityDef");
Method("CollectionDeck", "get_FormatType", "PegasusShared.FormatType");
InternalMethod("CollectionManagerDisplay", "ShowDeckHelper", "Void", "CollectionDeck", "System.Collections.Generic.List`1<TAG_CLASS>", "Boolean", "Boolean", "System.Nullable`1<CollectionUtils/ViewMode>");
Method("CollectionManagerDisplay", "OnDoneEditingDeck", "Void");
Method("DefLoader", "GetEntityDef", "EntityDef", "String");
Method("DefLoader", "GetCardDef", "DefLoader/DisposableCardDef", "String");
Method("CardDef", "GetPortraitTexture", "Blizzard.T5.AssetManager.AssetHandle`1<UnityEngine.Texture>", "TAG_PREMIUM", "Int32", "Boolean", "Boolean");
Method("CollectionDeckTray", "GetCurrentCardListContext", "DeckTrayCardListContent", "Boolean");
Method("DeckTrayCardListContent", "UpdateCardList", "Void", "EntityDef", "Boolean", "Actor", "System.Action");
Method("OverlayUI", "Get", "OverlayUI");
Method("OverlayUI", "AddGameObject", "Void", "UnityEngine.GameObject", "CanvasAnchor", "Boolean", "CanvasScaleMode");
Method("OverlayUI", "HasObject", "Boolean", "UnityEngine.GameObject");
Method("TooltipPanelManager", "UpdateKeywordHelpForCollectionManager", "Void", "EntityDef", "Actor", "TooltipPanelManager/Orientation");
Method("TooltipPanelManager", "HideKeywordHelp", "Void");
Field("Box", "m_BattleGroundsButton", "BoxScrollButton");
Field("Box", "m_CollectionButton", "BoxMenuButton");
Field("Box", "m_ArenaButton", "BoxMenuButton");
Field("Box", "m_GameModesButton", "BoxMenuButton");
Field("Box", "m_luckyDrawButtonController", "LuckyDrawButtonController");
Field("Box", "m_waitingForNetData", "Boolean", false);
Field("LuckyDrawBoxState", "DataModel", "Hearthstone.DataModels.LuckyDrawDataModel");
Method("Hearthstone.DataModels.LuckyDrawDataModel", "get_BoxId", "Int32");
Field("GameModeDisplay", "m_activeGameModeRecords", "System.Collections.Generic.List`1<GameModeDbfRecord>", false);
Field("GameModeDisplay", "m_selectedGameModeButtonDataModel", "Hearthstone.DataModels.GameModeButtonDataModel", false);
Field("GameModeDisplay", "m_backButton", "UIBButton", false);
InternalMethod("Box", "CanEnableUIEvents", "Boolean");
InternalMethod("Box", "SetupButtonText", "Void");
InternalMethod("Box", "UpdateBoxButtons", "Void");
InternalMethod("Box", "OnButtonPressed", "Void", "UIEvent");
InternalMethod("Box", "OnButtonMouseOver", "Void", "UIEvent");
InternalMethod("BoxScrollButton", "UpdateDownloadButtonIcon", "Void", "Boolean");
InternalMethod("BoxScrollButton", "UpdateDownloadProgress", "Void", "Boolean");
InternalMethod("GameModeDisplay", "InitializeGameModeSceneData", "Void");
InternalMethod("GameModeDisplay", "NavigateToSelectedMode", "Void");
InternalMethod("GameModeDisplay", "CanEnterMode", "Boolean", "String&", "GameModeDisplay/ModeLockedStatus&");
InternalMethod("GameModeDisplay", "GetModuleTagForGameMode", "Hearthstone.Core.Streaming.DownloadTags/Content", "GameModeDbfRecord");
Method("Box", "SetBoxButtonInteractions", "Void", "Boolean", "BoxMenuButton", "Boolean");
Method("Box", "OnTavernBrawlButtonPressed", "Void", "UIEvent");
Method("Box", "OnBattleGroundsButtonPressed", "Void", "UIEvent");
Method("Box", "OnLuckyDrawButtonPressed", "Void", "UIEvent");
Method("Box", "FireButtonPressEvent", "Void", "Box/ButtonType", "Boolean");
Method("LuckyDrawButtonController", "LoadLuckyDrawButton", "Void");
Method("LuckyDrawButtonController", "Show", "Void");
Method("LuckyDrawButtonController", "Hide", "Void");
Method("LuckyDrawButtonController", "RelayTriggerEvent", "Void", "String");
Method("LuckyDrawButtonController", "GetButton", "LuckyDrawButton");
Method("LuckyDrawButtonController", "GetWidget", "Hearthstone.UI.Widget");
Method("Hearthstone.UI.Widget", "get_IsInitialized", "Boolean");
Method("Hearthstone.UI.Widget", "RegisterEventListener", "Void", "Hearthstone.UI.Widget/EventListenerDelegate");
Method("Hearthstone.UI.Widget", "RemoveEventListener", "Void", "Hearthstone.UI.Widget/EventListenerDelegate");
Method("Hearthstone.UI.WidgetTemplate", "Initialize", "Void", "Boolean");
Method("Hearthstone.UI.WidgetTemplate", "EventReceived", "Hearthstone.UI.WidgetEventListenerResponse", "String", "Hearthstone.UI.TriggerEventParameters");
Method("LuckyDrawManager", "GetOrderedActiveStates", "System.Collections.Generic.IEnumerable`1<LuckyDrawBoxState>");
Method("LuckyDrawManager", "GetTimeRemainingForLuckyDraw", "System.TimeSpan", "Int32");
Method("LuckyDrawManager", "LuckyDrawEnabled", "Boolean", "Int32", "Boolean");
Method("LuckyDrawManager", "IsDataDirty", "Boolean");
Method("LuckyDrawManager", "TryGetButtonDataModelForBoxID", "Boolean", "Int32", "Hearthstone.DataModels.LuckyDrawButtonDataModel&");
Method("Hearthstone.DataModels.LuckyDrawButtonDataModel", "get_ButtonItemType", "LuckyDrawFeaturedType");
Method("Hearthstone.DataModels.LuckyDrawButtonDataModel", "get_ButtonPetVariantID", "Int32");
Method("Hearthstone.DataModels.LuckyDrawButtonDataModel", "get_ButtonHeroSkinID", "String");
Method("Hearthstone.DataModels.LuckyDrawButtonDataModel", "get_ButtonCustomPrefabId", "String");
Method("LuckyDrawUtils", "get_AssetReferenceLibrary", "LuckyDrawAssetReferenceLibrary");
Field("LuckyDrawUtils", "m_assetReferenceLibrary", "LuckyDrawAssetReferenceLibrary", false);
InternalMethod("LuckyDrawUtils", "GetAssetLibrary", "LuckyDrawAssetReferenceLibrary");
Method("LuckyDrawAssetReferenceLibrary", "TryGetAsset", "Boolean", "!!0", "String", "LibraryAssetBase&", "Boolean");
InternalMethod("AssetReferenceLibrary", "GetDeviceAssetPath", "String", "LibraryAssetBase");
Method("PetVariantDbfRecord", "get_PetIcon", "String");
Method("DefLoader", "LoadCardDefAsync", "Void", "String", "DefLoader/LoadDefCallback`1<DefLoader/DisposableCardDef>", "Object");
Method("DefLoader/DisposableCardDef", "get_CardDef", "CardDef");
Method("CardDef", "GetPortraitTexturePath", "String", "TAG_PREMIUM", "Int32", "Boolean", "TAG_PREMIUM&");
Method("Hearthstone.UI.VisualController", "HasState", "Boolean", "String");
Method("UIEvent", ".ctor", "Void", "UIEventType", "PegUIElement");
Field("UIEventType", "RELEASEALL", "UIEventType");
Method("PegUIElementProxy", "get_Owner", "PegUIElement");
Method("PegUIElementProxy", "set_Owner", "Void", "PegUIElement");
Method("Box", "IsInStateWithButtons", "Boolean");
Method("Box", "IsTransitioningToSceneMode", "Boolean");
Method("Box", "ShouldBeShowingState", "Boolean", "Box/State");
Method("Box", "GetRailroadManager", "BoxRailroadManager");
Method("BoxRailroadManager", "ShouldHideButtonType", "Boolean", "Box/ButtonType");
Method("BoxRailroadManager", "ShouldDisableButtonType", "Boolean", "Box/ButtonType");
Method("BoxMenuButton", "SetText", "Void", "String");
Method("PegUIElement", "ClearEventListeners", "Void");
Method("TooltipZone", "ShowBoxTooltip", "Void", "String", "String", "Int32");
Method("GameModeDisplay", "get_IsFinishedLoading", "Boolean");
Method("GameModeDisplay", "GetGameModeSceneDataModel", "Hearthstone.DataModels.GameModeSceneDataModel");
Method("CameraUtils", "FindProjectionCameraForObject", "UnityEngine.Camera", "UnityEngine.GameObject");
Field("UIBButton", "m_WiggleTime", "Single");
Field("UIBButton", "m_DepressTime", "Single");
Field("UIBButton", "m_RaiseTime", "Single");
Field("UIBButton", "m_ClickDownOffset", "UnityEngine.Vector3");
InternalMethod("UIBButton", "Depress", "Void");
InternalMethod("UIBButton", "Raise", "Void");
using var tweenStream = File.OpenRead(Path.Combine(Path.GetDirectoryName(path)!, "Blizzard.T5.iTween.dll"));
using var tweenPe = new PEReader(tweenStream);
MetadataReader tweenMetadata = tweenPe.GetMetadataReader();
var tweenType = tweenMetadata.TypeDefinitions.Select(tweenMetadata.GetTypeDefinition)
    .Single(type => tweenMetadata.GetString(type.Name) == "iTween");
bool stopTweenAvailable = tweenType.GetMethods().Select(tweenMetadata.GetMethodDefinition).Any(method =>
{
    var signature = method.DecodeSignature(names, (object?)null);
    return tweenMetadata.GetString(method.Name) == "StopByName" && (method.Attributes & MethodAttributes.Public) != 0
        && (method.Attributes & MethodAttributes.Static) != 0 && signature.ReturnType == "Void"
        && signature.ParameterTypes.SequenceEqual(new[] { "UnityEngine.GameObject", "String" });
});
if (!stopTweenAvailable) throw new InvalidOperationException("Native arrow tween cancellation API is unavailable");
checks++;
using var textStream = File.OpenRead(Path.Combine(Path.GetDirectoryName(path)!, "Blizzard.T5.UberText.Runtime.dll"));
using var textPe = new PEReader(textStream);
metadata = textPe.GetMetadataReader();
types = metadata.TypeDefinitions.ToDictionary(handle => names.GetTypeFromDefinition(metadata, handle, 0));
Method("UberText", "set_UseEditorText", "Void", "Boolean");
Field("UberTextRenderToTexture", "viewMatrix", "UnityEngine.Matrix4x4", false);
Field("UberTextRenderToTexture", "projectionMatrix", "UnityEngine.Matrix4x4", false);
Field("UberTextRenderToTexture", "m_renderTexture", "UnityEngine.RenderTexture", false);
Method("UberTextRenderToTexture", "InitOnRenderObject", "Void", "UnityEngine.GameObject", "UnityEngine.Vector2Int");
Method("UberTextRenderToTexture", "DoRenderToTexture", "Void", "UnityEngine.MeshRenderer");
Method("UberTextRenderToTexture", "Destroy", "Void");
using var unityStream = File.OpenRead(Path.Combine(Path.GetDirectoryName(path)!, "UnityEngine.CoreModule.dll"));
using var unityPe = new PEReader(unityStream);
metadata = unityPe.GetMetadataReader();
types = metadata.TypeDefinitions.ToDictionary(handle => names.GetTypeFromDefinition(metadata, handle, 0));
Method("UnityEngine.Graphics", "Blit", "Void", "UnityEngine.Texture", "UnityEngine.RenderTexture", "UnityEngine.Vector2", "UnityEngine.Vector2");
Method("UnityEngine.Material", "GetColor", "UnityEngine.Color", "String");
Method("UnityEngine.MaterialPropertyBlock", "SetColor", "Void", "String", "UnityEngine.Color");
Console.WriteLine($"Passed {checks} native API checks against {Path.GetFileName(path)} (metadata only).");

sealed class SignatureNames : ISignatureTypeProvider<string, object?>
{
    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
    {
        TypeDefinition type = reader.GetTypeDefinition(handle);
        string name = reader.GetString(type.Name);
        if (type.IsNested) return GetTypeFromDefinition(reader, type.GetDeclaringType(), 0) + "/" + name;
        string ns = reader.GetString(type.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }
    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
    {
        TypeReference type = reader.GetTypeReference(handle);
        string name = reader.GetString(type.Name), ns = reader.GetString(type.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }
    public string GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle, byte kind)
        => reader.GetTypeSpecification(handle).DecodeSignature(this, context);
    public string GetPrimitiveType(PrimitiveTypeCode code) => code.ToString();
    public string GetGenericInstantiation(string type, ImmutableArray<string> args) => type + "<" + string.Join(",", args) + ">";
    public string GetByReferenceType(string type) => type + "&";
    public string GetSZArrayType(string type) => type + "[]";
    public string GetArrayType(string type, ArrayShape shape) => type + "[" + new string(',', shape.Rank - 1) + "]";
    public string GetPointerType(string type) => type + "*";
    public string GetPinnedType(string type) => type;
    public string GetModifiedType(string modifier, string type, bool required) => type;
    public string GetGenericMethodParameter(object? context, int index) => "!!" + index;
    public string GetGenericTypeParameter(object? context, int index) => "!" + index;
    public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";
}
