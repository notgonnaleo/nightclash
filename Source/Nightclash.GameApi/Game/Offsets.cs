namespace Nightclash.GameApi.Game;

/// <summary>
/// Every game address the mod uses, as an offset from the exe's base address (<see cref="GameMemory.ExeBase"/>).
/// All verified on exe 1.3.3.0 (game 1.03.3); a game patch can move any of them.
/// Source of each one: .claude/re/MEMORY_MAP.md, section named in its comment. - I will probably update the path later.
/// An offset is never the full value we need, it's just the key piece that we add to the address that we are looking. 
/// </summary>
internal static class Offsets
{
    /// <summary>
    /// The only exe version these offsets were verified on. Any other version: the mod reads nothing.
    /// </summary>
    public const string GameVersion = "1.3.3.0";

    /// <summary>
    /// On this static class we are storing offsets that doesn't really lives inside an specific group like WorldChrMan or Chr,
    /// this means that every offset in this class is a value direct on the game exe.
    /// </summary>
    public static class Executable
    {
        public const int WorldChrManSlot = 0x3C0F0A8;
        public const int PlayerClassTable = 0x2C307F8;
        public const int AiControllerClassTable = 0x2C09558; // "ComManipulator": the controller of a character the game's AI plays (MEMORY_MAP §42, game 1.03.3)
        public const int AiHostTarget = 0x39877D0; // who the AI takes as "the host player" (a Character.ListEntry), written again at every question about a target (MEMORY_MAP §42, game 1.03.3)
        public const int EventFlagManager = 0x3C115A8;
        public const int ItemManager = 0x3C131C8; // "CSGaitemImp": the item instances (a weapon's custom row and skill live here)
        public const int ParamRepository = 0x3C28880; // the loaded params, to check a weapon exists in this build
        public const int PhysicsModuleClassTable = 0x2C13720; // vtable of CSChrPhysicsModule, proves a pointer really is the player's
        public const int SessionManager = 0x3C21EC8; // "CSSessionManager": the online session this game is in
        public const int MessageRepository = 0x3C246A8; // "MsgRepository": every text table (FMG) the game has loaded
        public const int GameLobby = 0x3C21FC8; // the game's multiplayer lobby object (not CSSessionManager): see GameLobby
        public const int MenuManager = 0x3C149D8; // "CSMenuMan": the game's windows (MEMORY_MAP §33)
        public const int PlainWindowPartVtable = 0x2BE4990; // what a found part's first field is set back to before GameFunctions.ReleaseWindowPart: SideMenuRepository (game 1.03.3)
        public const int NameEntryMovie = 0x2C435A0; // the name of the name-entry box's layout, as GameFunctions.CreateNameEntry takes it (game 1.03.3)
        public const int ScaleformManager = 0x3C299C8; // what loads and runs the game's layout files (GFX_UI §11)
        public const int Party = 0x3C21F48; // native expedition settings and ready call
        public const int WorldPlayAreaManager = 0x3C13158; // the expedition's day clock and the circle; null outside an expedition (MEMORY_MAP §16)
        public const int MapItemManager = 0x3C10B68; // "MapItemMan": items lying on the ground (MEMORY_MAP §22, §24)
        public const int ScriptEnvironment = 0x3C1D3D8; // the object behind the action scripts' env(id) calls (MEMORY_MAP §14)
        public const int TitleSteps = 0x39AFD40; // the main menu's step table, entries of {function, name} (MEMORY_MAP §34)
        public const int GameDataMan = 0x3C078D0; // "GameDataMan": what the character's save holds (MEMORY_MAP §24)
        public const int GameMan = 0x3C13258; // "GameMan": among others, which save slot is loaded (MEMORY_MAP §36, game 1.03.3)
        public const int NoStaminaCostOutOfBattle = 0x398D332; // u8, the game's "PlayerNoStaminaConsume_onNonBattle": 1 (the game's default) = stamina is not spent out of battle (MEMORY_MAP §37, game 1.03.3)
        public const int TeamRelationEnemy = 0x398D3F8; // the "only an enemy" rule a cell of the team table can point to (MEMORY_MAP §38, game 1.03.3)
        public const int TeamRelationFriendAndEnemy = 0x398D400; // the "friend and enemy at once" rule (MEMORY_MAP §38, game 1.03.3)
        public const int TeamRelationTable = 0x398D410; // 81 x 81 pointers, [owner's team * 81 + target's team]: how each team treats the other (MEMORY_MAP §38, game 1.03.3)

    }

    /// <summary>
    /// "GameDataMan" in the game (game 1.03.3).
    /// </summary>
    public static class GameDataMan
    {
        public const int NpcPlayerRecords = 0x28; // pointer to NpcPlayerRecordCount pointers, 0 = free: the player data of each Nightfarer a computer plays (exe+0x1FE590, MEMORY_MAP §42)
        public const int NpcPlayerRecordCount = 40;
        public const int MenuChoices = 0xA8; // pointer to what the menus remember, saved with the character: see MenuChoices
    }

    /// <summary>
    /// What the menus remember between visits, saved with the character (game 1.03.3).
    /// </summary>
    public static class MenuChoices
    {
        public const int NumberOfPlayers = 0x104F; // same values as ExpeditionSettings.NumberOfPlayers; the expedition menu starts with it
    }

    /// <summary>
    /// "GameMan" in the game (MEMORY_MAP §36, game 1.03.3). Read by SaveRepository.
    /// </summary>
    public static class GameMan
    {
        public const int SaveSlot = 0xA70; // i32, the loaded character's save slot 0 to 9, -1 = none
    }

    /// <summary>
    /// "WorldPlayAreaManager" in the game: the day clock (07:00 to 23:59:59) and the circle of the Night's Tide that runs on it
    /// (MEMORY_MAP §16). Read and written by NightTideRepository.
    /// </summary>
    public static class PlayArea
    {
        public const int ClockValue = 0xF8; // u64, 0 = no clock
        public const int Clock = 0x100; // packed u64: hour bits 34-38, minute 39-44, second 45-50
        public const int Speed = 0x118; // f32 game seconds per real second (72.9 in a normal expedition)
        public const int SetHour = 0x124; // i32 set-time mailbox, -1 = empty; the game takes it when all three are valid
        public const int SetMinute = 0x128;
        public const int SetSecond = 0x12C;
        public const int CircleActive = 0x159; // u8, 0 = no circle (the game then counts every place as inside)
        public const int CentreX = 0x250; // f32 the circle's centre now, in the physics frame: minus Character.GridOrigin of the local player = our Position frame
        public const int CentreZ = 0x258;
        public const int Radius = 0x260; // f32 the circle's radius now (metres)
        // The circle is computed from the clock between stage records (0x20 bytes: x, 230, z, radius at +0xC); Day 2 has three
        // (initial, first-circle end, final) and the manager keeps a copy of the day's records. The final ones hold 40 m.
        public const int DayTwoFinalRadius = 0xE8;
        public const int CopyFinalRadius = 0x1E0;
        public const int Stage = 0x154; // u8: the stage record the circle closes to, or stands at (0 = initial, 1 = first circle's end, 2 = final)
        // The copy of the day's records: three of them, each centre local to a 256 m map tile.
        public const int StageRecords = 0x190;
        public const int StageRecordSize = 0x20;
        public const int StageTileX = 0x01; // u8
        public const int StageTileZ = 0x02; // u8
        public const int StageX = 0x04; // f32
        public const int StageZ = 0x0C; // f32
        public const int StageRadius = 0x10; // f32
    }

    /// <summary>
    /// Also known as "MsgRepository": the loaded text tables (FMG), one per category.
    /// </summary>
    public static class MessageRepository
    {
        public const int Table = 0x08; // pointer to a row of pointers; its first one points at the FMG addresses, one per category
        public const int CategoryCount = 0x14;
    }

    /// <summary>
    /// A text table (FMG file) as loaded in memory.
    /// </summary>
    public static class TextTable
    {
        public const int GroupCount = 0x0C;
        public const int TextOffsets = 0x18; // pointer to the u64 offsets of each text, from the table start
        public const int Groups = 0x28; // GroupCount x { u32 first offset index, u32 first id, u32 last id, pad }
        public const int GroupSize = 0x10;
    }

    /// <summary>
    /// One row of UserDispLogParam: a toast (the messages at the bottom right).
    /// </summary>
    public static class ToastRow
    {
        public const int TextId = 0x00; // a CL_MenuText id; the toast function shows nothing when it is negative
        public const int IconId = 0x18; // 0 or less = no icon
    }

    /// <summary>
    /// One row of FeTextEffectParam: a banner (the big centre-screen texts such as "YOU DIED"). Row 0 is all "none" values.
    /// </summary>
    public static class BannerRow
    {
        public const int Effect = 0x00; // which banner style plays (row 0: 0)
        public const int TextId = 0x04; // a CL_MenuText id (row 0: -1)
        public const int SoundId = 0x08; // the sound with it (row 0: -1)
        public const int SecondTextId = 0x14; // the text of the part "Text_1", for the styles that have one (-1: none)
        public const int ThirdTextId = 0x18; // the text of the part "Text_2" (-1: none)
    }

    /// <summary>
    /// Also known as "CSSessionManager".
    /// </summary>
    public static class SessionManager
    {
        public const int Role = 0x0C; // int: 3 = host, 6 = client, 0 = no session (a host migration flips it on the new host)
    }

    /// <summary>
    /// Addresses of game functions we call (not fields). They use the game's per-thread heap,
    /// so they must only run on the game's own thread (GameThread): calling them from our thread crashed the game.
    /// </summary>
    public static class GameFunctions
    {
        // The main menu's steps 2, 3 and 7, all (step, time): MainMenuRepository (MEMORY_MAP §34).
        public const int CanCommence = 0x9E8D20; // (rcx menu) -> bool: the Commence button's "may press"; its only callers are CallSites.CommencePress and the two "greyed out?" checks: ExpeditionMenuRepository (game 1.03.3, Ghidra 2026-12-15)
        public const int MenuTextGetter = 0x7AC800; // (out, edx = CL_MenuText id): asks before Seamless Co-op's LookupEntry hook: ExpeditionMenuRepository (MEMORY_MAP CL_MenuText getter)
        public const int TitleBeginLogo = 0xC49710;
        public const int TitleBeginTitle = 0xC49A50;
        public const int TitleGameStepWait = 0xC4A230; // every frame while a character is loaded
        public const int LetterboxCheck = 0x1B8B286; // the je (74 66) "aspect denominator is 0 -> full window size": DisplayRepository (MEMORY_MAP §30)
        public const int ReviveHitAfterPause = 0x66DFFC; // in the revive-hit function, right after the hit's pause store (exe+0x66DFF4); DownedRepository's hit patch goes on here for a cancelled hit (MEMORY_MAP §6)
        public const int ReviveBarStore = 0x66DFC4; // movss [rdi+0x714], xmm1 in the revive-hit function (rdi victim, rsi hitter) (MEMORY_MAP §6)
        public const int ReviveCheck = 0x675159; // cmp byte [rbx+0x732], 0 in the per-frame downed update: a set flag starts the get-up (MEMORY_MAP §6)
        public const int ReviveNoEvent = 0x67539F; // mov word [rbx+0x731], 0: where that update goes when there is no revive event (MEMORY_MAP §6)
        public const int CharacterOfModule = 0x42C120; // (character module) -> its character: mov rax, [rcx+8]; ret (MEMORY_MAP §21)
        public const int ControlsCharacter = 0x519EF0; // (WorldChrMan*, session player id*) -> bool: whether this game owns the piece of map the character belongs to; never true for a player (MEMORY_MAP §40, game 1.03.3)
        public const int RuneCredit = 0x668380; // (local player, amount, dying character, flag): adds kill runes to the local player (MEMORY_MAP §21)
        public const int ItemDrop = 0x576110; // GAME THREAD. (MapItemMan, item vector, f32 pos[3], u32* map id, f32 yaw) -> bool: items on the ground (MEMORY_MAP §24)
        public const int ItemDropEntry = 0x578A60; // (0x50-byte entry, u32* item id, u16 count): one entry of the drop vector (MEMORY_MAP §24)
        public const int CharacterMapId = 0x66B7C0; // (PlayerIns, u32* out) -> u32*: the map id a drop is made in (MEMORY_MAP §24)
        public const int CharacterBlockPosition = 0x66B800; // (PlayerIns, f32[3] out) -> f32*: the block-local position for a drop (MEMORY_MAP §24)
        public const int FileQueueIdle = 0x27D66E0; // (CSFile*, u32 queue 0..4) -> bool: nothing left to load in that queue (MEMORY_MAP §17)
        public const int WorldReady = 0x6348D0; // (manager, u8 0) -> bool: maps, characters and objects around the player are ready (MEMORY_MAP §17)
        public const int RespawnSequenceStart = 0x5C4810; // (ctx, seq), void: the first step of a dead player's comeback; queues the fade and the respawn (MEMORY_MAP §17)
        public const int LuaToInteger = 0x1676F10; // (Lua state, index) -> int: 0 when out of range or not a number, never raises (MEMORY_MAP §14)
        public const int ScriptEnvironmentSwitch = 0x408030; // (id, Lua state, character, r9) -> answer: what ScriptEnvironment.Switch holds (MEMORY_MAP §14)
        public const int FrameUpdate = 0x53E600; // (manager, rdx) runs every frame on the game thread: GameThread hooks its call (CallSites.FrameUpdate)
        public const int FeUpdate = 0x7C5710; // (CSFeMan*, float dt in xmm1, r8, r9) -> rax: the menu system's update, every frame on the game thread; ToastRepository hooks its call (CallSites.FeUpdate, MEMORY_MAP §13)
        public const int HudUpdate = 0x99D860; // GAME THREAD. (HUD, float dt in xmm1): the combat screen's update, every frame while it exists. The HUD starts with its own scene, what FindWindowPart takes: HudTimerRepository hooks its call (CallSites.HudUpdate, MEMORY_MAP §20)
        public const int RemoveItem = 0x1F3E90; // (EquipGameData*, inventory index, signed quantity change, u8)
        public const int EquipWeapon = 0x1F3430; // (EquipGameData*, hand slot 0..5, inventory index, bool)
        public const int ClearHand = 0x1F1540; // (EquipGameData*, hand slot 0..5, u8): puts Unarmed in the slot, what the game's own menu calls to unequip
        public const int AddItem = 0x1F05F0; // (EquipGameData*, item definition*, quantity, u8, u8, u8) -> inventory index
        public const int FindFreePouchSlot = 0x1F2540; // (EquipGameData*) -> first free pouch slot (32..49), -1 when full
        public const int AssignPouchItem = 0x1F3960; // (EquipGameData*, pouch slot, inventory index)
        public const int SetLevel = 0x209E20; // (PlayerGameData*, level): writes the level and the attributes, not max HP / FP
        public const int RecalculateStats = 0x20DCD0; // (PlayerGameData*): max HP / FP / stamina from the attributes
        public const int ForceDeath = 0x601410; // GAME THREAD. (PlayerIns*, u8 runes): event 2004[4]; 0 sets PlayerIns+0x1F4 |= 6 first, then the death exe+0x3CE6D0 (MEMORY_MAP §17)
        public const int AddSpEffect = 0x609F40; // GAME THREAD. (character*, i32 SpEffect id) -> bool: event 2004[8] (MEMORY_MAP §17)
        public const int RemoveSpEffect = 0x601210; // GAME THREAD. (character*, i32 SpEffect id) -> bool: event 2004[21] (MEMORY_MAP §17)
        public const int SendPlayerData = 0xDE20E0; // (): sends the local player's equipment to the session, what the other games draw. Not the level
        public const int SendPacket = 0xDF24D0; // GAME THREAD. (SessionManager, packet type, bytes*, size): sends one message to every other game of the session (MEMORY_MAP §39)
        public const int ClearChoices = 0x85FBE0; // GAME THREAD. (choice list): removes every row (MEMORY_MAP §33)
        public const int AddChoice = 0x85FAA0; // GAME THREAD. (choice list, 16-byte row*): copies the row in and sets the result to -1 (MEMORY_MAP §33)
        public const int OpenChoiceWindow = 0x86BB90; // GAME THREAD. (window* out, title text id, u8 title table, u8 kind): shows the rows as a window (MEMORY_MAP §33)
        public const int CreateListJob = 0x865960; // GAME THREAD. (ListRequest*, job** out, ComponentStack*): what OpenChoiceWindow runs to make the window, as a job for whoever queues it (GFX_UI §11)
        public const int CreateResultJob = 0x878070; // GAME THREAD. (job** out, ComponentStack*) -> out: the Result screen after an expedition, 05_100_result (GFX_UI §11)
        public const int LoadLayout = 0xEB87D0; // GAME THREAD. (ScaleformManager, LayoutRequest*): loads menu/(name).gfx in the background, once per name (GFX_UI §11)
        public const int IsLayoutLoaded = 0xEB8630; // GAME THREAD. (ScaleformManager, LayoutRequest*) -> u8 (GFX_UI §11)
        public const int OpenLayout = 0x810430; // GAME THREAD. (job** out, context, LayoutRequest*, window factory) -> out: queues a window with a layout file (GFX_UI §11)
        public const int UpdateListWindow = 0x7F1190; // GAME THREAD. (window, float seconds, argument): the per-frame update every list window shares (GFX_UI §11)
        public const int ListRowInCell = 0x781B60; // (ListWindow.Grid, i32 column and line*) -> i32: the row that visible cell shows (GFX_UI §11)
        public const int FindListCell = 0x781A60; // (ListWindow.Grid, part* out, i32 column and line*) -> out; the part must be released (GFX_UI §11)
        public const int DrawListRow = 0x7EFC00; // (ListRow*, part*): text, icon and visibility of one row in its cell; releases the part (GFX_UI §11)
        public const int ChooseListRow = 0x7F1CF0; // GAME THREAD. (window, ListRow*, u8 1), void: runs the row's action and closes the window (GFX_UI §11)
        public const int CreateTextInput = 0x874600; // GAME THREAD. (job** out, MenuWindow.Components, utf-16 text, i32 x and y*, std::function<void(text)>*): the typing box, 16 characters (GFX_UI §11)
        public const int QueueWindowJob = 0x80D270; // GAME THREAD. (MenuWindow.JobQueue, job**): runs it on top of the window; takes the reference (GFX_UI §11)
        public const int IsWindowQueueEmpty = 0x80D250; // (MenuWindow.JobQueue) -> u8 (GFX_UI §11)
        // The name-entry box on its own (no window under it), as the character-name field opens it: NameEntryRepository.OpenNameEntryBox
        // (game 1.03.3, seen working in game with the loadout names).
        public const int CreateNameEntry = 0x85A0E0; // GAME THREAD. (job** out, MenuController + NameEntryContext, NameEntryConfig*, movie request*, menu string*, std::function*)
        public const int PushMenuJob = 0x850CA0; // GAME THREAD. (MenuController, menu* out, parent* out, job**): shows the job as a menu
        public const int InitNameEntryConfig = 0xFA24C0; // (NameEntryConfig*)
        public const int DestroyNameEntryConfig = 0xFA2500; // (NameEntryConfig*)
        public const int SetNameEntryConfigText = 0x107ED0; // (NameEntryConfig*, utf-16 text, length)
        public const int InitMenuString = 0x110C20; // (menu string + 8, NameEntryConfig.FirstField, utf-16 text)
        public const int DecrementReference = 0x214EB90; // (counter*) -> i32: at 1 the caller frees the object, as the game does (what the number is: UNKNOWN)
        public const int FindWindowPart = 0x792FA0; // (scene, part* out, "A/B" ascii format string) -> out; the part must be released (GFX_UI §10)
        public const int ReleaseWindowPart = 0xECAAE0; // (part + WindowPart.Value) (GFX_UI §10)
        public const int SetPartText = 0x792C70; // (part + WindowPart.TextTarget, utf-16 text): does nothing when the part does not exist (GFX_UI §10)
        public const int SetPartVisible = 0x777770; // (part, u8): does nothing when the part does not exist (GFX_UI §10)
        public const int SetPartIcon = 0x794E30; // (part, icon*, u8 1 = keep the part's size): paints the icon over the shape in the part and shows it, or hides the part when the texture is not there (GFX_UI §11)
        public const int ShowPartFrame = 0x792620; // (part + WindowPart.FrameTarget, edx = frame, the first is 1): stops the part's animation on that frame; does nothing when it already stands there (game 1.03.3, GFX_UI §10)
        public const int SetPartPosition = 0xED0CC0; // (part + WindowPart.Value, float x in xmm1, float y in xmm2): does nothing when the part does not exist (game 1.03.3, GFX_UI §10)
        public const int CloseWindows = 0x8668E0; // GAME THREAD. (): closes the game's windows, what a dialogue's ForceCloseMenu runs (MEMORY_MAP §33)
        public const int ShowToast = 0x86833F; // (UserDispLogParam row, chr, u8 kind, u32 id, a5, a6): shows that row as a toast
        public const int FindCharacterByMapId = 0x5197E0; // (WorldChrMan*, u32 map id) -> character or null
        public const int CreateCharacter = 0x4ABC40; // GAME THREAD. (character list, CharacterRequest*) -> character or null when its first 20 places are taken (MEMORY_MAP §18, §42)
        public const int DestroyCharacter = 0x51B2B0; // GAME THREAD. (WorldChrMan*, character): takes it out of its list and frees it (MEMORY_MAP §18)
        public const int RegisterOwner = 0x4EAFE0; // GAME THREAD. ([WorldChrMan + CharacterOwners], Character.SessionId*, u8 1 = this game plays the character): what the game calls on each character it adds in a session (MEMORY_MAP §42)
        public const int CreateCompanion = 0x4ABDF0; // GAME THREAD. (character list, CharacterRequest*, u8 the owner's player number, i32 slot 0 to 9 of that player) -> character, or null when the slot is taken (game 1.03.3, MEMORY_MAP §39, §42)
        public const int ClaimCharacter = 0x4EA470; // GAME THREAD. ([WorldChrMan + CharacterOwners], Character.SessionId*, u32 priority): tells the other games of the session that this game plays the character (game 1.03.3, MEMORY_MAP §42)
        public const int PlayAnimation = 0x42A5E0; // GAME THREAD. (CharacterModule.Event, i32* animation): the character plays it at once (MEMORY_MAP §42)
        public const int IsInParty = 0xAED340; // (party information) -> bool: whether "the host player" of the AI is looked up in the session; false = this game's own player (MEMORY_MAP §42)
        public const int FindCharacterByHandle = 0x518F30; // (WorldChrMan*, u64* handle) -> character or null
        public const int AddMapPin = 0x9040E0; // (view model, out, marker record + 4, a4) -> bool: false = the pin is not added
        public const int AddWorldMarker = 0x7D7030; // (marker list, marker record): collects the marker drawn in the 3D world
        public const int SyncMarkerBeam = 0xEDBBD0; // (context, u32 index, marker record): the marker's beam of light
        public const int PlayMarkerReceivedSound = 0xB9DD80; // (marker record): plays sound 7300 for a marker another player placed, and starts the time in which it can be answered
        public const int ShowMarkerToast = 0xBA0990; // (marker record, character, u8 1 = it answers the marker): the toast of a placed marker, a location or an item (rows 6000-6034 and 6100-6130)
        public const int PlayMenuSound = 0x870290; // (sound request*: i32 sound id first; a negative id plays nothing)
        public const int CommenceChecks = 0x9EEBFB; // first instruction after the prologue of the Commence checks (mov rcx, [rip+..], 7 bytes; ExpeditionMenuRepository's detour); r14 = the expedition menu
        public const int CommenceNotice = 0x9EEC1D; // the Commence checks' own branch that shows an OK dialog with CL_Dialogues text 506040 and returns
        public const int CommencePartyChecks = 0x9ED0AB; // the same instruction in Commence's party path (menu state 2, exe+0x9ED090); rsi = the expedition menu
        public const int CommencePartyNotice = 0x9ED0CD; // the party path's own branch to the same 506040 dialog
        public const int StartLobbyJob = 0xDFD0C0; // (GameLobby*) -> u8: makes the game's multiplayer lobby, as Invite Members does, with no window
        public const int LeaveLobby = 0xDFD940; // (GameLobby*, u8 reason): leaves the game's lobby (the game's callers pass 0)
        public const int SetTargets = 0x8DEE80; // (unused, target list object, u8 0): keeps the leader's own chosen cards
        public const int SendSettings = 0xDF9E90; // (Party*, settings*): the party leader sends the expedition settings to everyone
        public const int SetReady = 0xDFA0A0; // (Party*, u8 ready): marks this player ready; all ready = the game departs
    }

    /// <summary>
    /// "CSMenuMan" in the game (Executable.MenuManager).
    /// </summary>
    public static class MenuManager
    {
        public const int OpenWindows = 0x48; // u32 bits, worked out again every frame: which kinds of window are open
        public const int Controller = 0xA0; // pointer, see MenuController
    }

    /// <summary>
    /// The object behind MenuManager.Controller: the window that is open and the choice list of the dialogues.
    /// </summary>
    public static class MenuController
    {
        public const int WindowJob = 0x100; // pointer, 0 = no window
        public const int WindowId = 0x180; // u64, counts up with every window
        public const int Choices = 0x188; // the choice list: its rows, then Choice
        public const int Choice = 0x190; // i32: the number of the chosen row, -1 = none
        public const int NameEntryContext = 0x10; // what GameFunctions.CreateNameEntry takes (game 1.03.3)
    }

    /// <summary>
    /// The settings of the name-entry box (GameFunctions.InitNameEntryConfig makes one, game 1.03.3).
    /// </summary>
    public static class NameEntryConfig
    {
        public const int Size = 0x78;
        public const int FirstField = 0x00; // pointer, passed on to GameFunctions.InitMenuString (what it is: UNKNOWN)
        public const int MaxLength = 0x60; // i32
        public const int InputOptions = 0x68; // i32: 6 = the options of the character-name field
        public const int MaxLengthAgain = 0x6C; // i32: the game reads the length from here too
        public const int X = 0x70; // i32: top left corner on the 1920x1080 screen
        public const int Y = 0x74; // i32
    }

    /// <summary>
    /// What GameFunctions.OpenLayout is asked to open: a number and flag of the game's, then the file name.
    /// </summary>
    public static class LayoutRequest
    {
        public const int FileName = 0x08; // utf-16, without folder and ".gfx"; the game keeps the pointer
    }

    /// <summary>
    /// "MenuWindow" in the game: an open window.
    /// </summary>
    public static class MenuWindow
    {
        public const int JobQueue = 0x10; // what runs on top of the window, one at a time; the window takes no input meanwhile
        public const int Components = 0x50; // "ComponentStack": what a job opened from the window needs
        public const int Scene = 0x120; // where GameFunctions.FindWindowPart starts to look
    }

    /// <summary>
    /// "CommandSelectDialog" in the game: a MenuWindow with a list of rows.
    /// </summary>
    public static class ListWindow
    {
        public const int Grid = 0xDE8; // see ListGrid
        public const int Rows = 0x17C8; // pointer to the first ListRow
        public const int RowsEnd = 0x17D0;
    }

    /// <summary>
    /// "GridControl" in the game: which rows of a list are in view, and where.
    /// </summary>
    public static class ListGrid
    {
        public const int CurrentRow = 0xD4; // i32, from 0
        public const int Columns = 0xD8; // i32, in view
        public const int Lines = 0xDC; // i32, in view
    }

    public static class ListRow
    {
        public const int Size = 0x220;
        public const int Text = 0x10; // utf-16 pointer, not owned; null = the game's own string object after it
    }

    /// <summary>
    /// What GameFunctions.SetPartIcon paints.
    /// </summary>
    public static class MenuIcon
    {
        public const int Size = 0x40;
        public const int Scale = 0x34; // f32, the game's constructors put 0.1
        public const int Kind = 0x38; // u8: 3 = MENU_MenuIcon_(number)
        public const int Number = 0x3C; // i32
    }

    /// <summary>
    /// "SceneObjProxy" in the game: a part of a window, filled by GameFunctions.FindWindowPart.
    /// </summary>
    public static class WindowPart
    {
        public const int TextTarget = 0x08;
        public const int FrameTarget = 0x18;
        public const int Value = 0x28;
    }

    /// <summary>
    /// The game's multiplayer lobby object (Executable.GameLobby).
    /// </summary>
    public static class GameLobby
    {
        public const int Active = 0x00; // u32: not 0 while a lobby is held
        public const int Members = 0x30; // begin / end pointers (+0x38) of the members, MemberSize bytes each
        public const int MemberSize = 0xF0;
        public const int State = 0x70; // u8: 3 = held, 8 = leaving; a new lobby job only when (state & 0xF9) == 0 and state != 4
    }

    /// <summary>
    /// The expedition menu at the Roundtable table (r14 in the Commence checks).
    /// </summary>
    public static class ExpeditionMenu
    {
        public const int Settings = 0xFC8; // pointer to the matchmaking settings the menu edits
    }

    /// <summary>
    /// The expedition settings (what the Commence button sends).
    /// </summary>
    public static class ExpeditionSettings
    {
        public const int Size = 0x80; // as far as SendSettings reads it
        public const int Kind = 0x00;
        public const int NumberOfPlayers = 0x49; // 2 = one player, 1 = two, 0 = three
        public const int TargetList = 0x50; // the list object SetTargets takes; its begin / end pointers follow
        public const int TargetsBegin = 0x58; // i32 card rows (NightBossMenuParam) chosen in the expedition list
        public const int TargetsEnd = 0x60;
    }

    /// <summary>
    /// Calls (E8 rel32) inside the HUD's per-frame code that look up who to draw. Each one is pointed at our hook, which calls
    /// the same game function and answers "nothing" for a rival. The function each site calls is in GameFunctions.
    /// </summary>
    public static class HudCallSites
    {
        public const int MapAndCompass = 0xC3C04D; // FindCharacterByMapId, in the map pin loop: the player on the world map and the compass
        public const int PartyBar = 0x7DAAA4; // FindCharacterByHandle, in the party bar producer: portrait, name and HP at the top left
        public const int NameTag = 0x7DA1F9; // FindCharacterByHandle, in the overhead tag producer: the name over the head and its arrow
        public const int MarkerOnMap = 0x911B13; // AddMapPin, in the view model's pin sync: a placed marker on the map and the compass
        public const int MarkerInWorld = 0x7D9908; // AddWorldMarker, in the 3D marker producer: the placed marker in the world
        public const int MarkerBeam = 0xEE220B; // SyncMarkerBeam, in the marker sfx sync: the placed marker's green beam
        public const int MarkerReceivedSound = 0xBA0F7C; // PlayMarkerReceivedSound, where a marker placed by another player arrives
        public const int MarkerToast = 0xBA1061; // ShowMarkerToast, same place: "Ally is showing location", "Ally desires equipment"
        public const int MarkerSound = 0xBA108D; // PlayMenuSound, same place: the second sound (7320) of a marker with no toast; rbx = the marker record
        public const int MarkerAnswerToast = 0xBA1133; // ShowMarkerToast, where a player's answer to a marker arrives: "Ally is also showing location"
        public const int MarkerAnswerToastOwn = 0xBA12DE; // the same call, where the answer goes through the player who placed the marker
    }

    /// <summary>
    /// The pause menu's Status page (CS::MultiPlayerStatusDialog, layout 02_070_status): one CS::PlayerStatusViewItem per party
    /// member (built in exe+0xA98D30 from the party member info), drawn into a row, and the detail panel of the selected one.
    /// Each row is a "row view" (0x528 bytes, bound to the row's parts in exe+0x8FD3B0): one menu component per part, each holding
    /// the part at +0x08. Game 1.03.3, Ghidra 2026-12-16 (SCOREBOARD §10).
    /// </summary>
    public static class StatusPage
    {
        public const int RowFillCall = 0xA99E9F; // RowFill, in the per-row update exe+0xA99E20: fills one row view from its item
        public const int RowFill = 0x8FD5E0; // (item*, row view*) -> item: name, platform id, level, portrait, colour bar
        public const int ItemHandle = 0x08; // u64: the player's character handle, or -1 (low 32 bits) for a member not loaded
        public const int RowPlatformId = 0x240; // row view: the PlatformId component (a CSMenuLabelComponent)
        public const int RowLevel = 0x358; // row view: the Level component; our fields sit in the Level clip
        public const int ComponentPart = 0x08; // menu component: the part it is bound to (a SceneObjProxy)
        public const int DetailFindCharacter = 0xA9AD55; // FindCharacterByHandle, in exe+0xA9ABE0: whose stats, armaments and effects the right panel shows (the selected row's)
        public const int EquipListFindCharacter = 0xA94515; // FindCharacterByHandle, in exe+0xA94430: whose equipment the list under the rows shows
    }

    /// <summary>
    /// Other calls (E8 rel32) pointed at our hook. The function each site calls is in GameFunctions.
    /// </summary>
    public static class CallSites
    {
        public const int CommencePress = 0x9EB57D; // CanCommence, in the Commence button's press (exe+0x9EB570): false = the "cannot" sound (600) and nothing else (game 1.03.3, Ghidra 2026-12-15)
        public const int CommenceGreyedA = 0x9EB518; // CanCommence, in exe+0x9EB510 = !CanCommence, the button's "greyed out?" check next to its press (same read)
        public const int CommenceGreyedB = 0x9EA338; // CanCommence, in exe+0x9EA330 = !CanCommence, the same check of the button's other functor table (same read)
        public const int FrameUpdate = 0x637EEE; // GameFunctions.FrameUpdate(rcx manager, rdx), its only direct call: GameThread's per-frame hook (game 1.03.3, static read 2026-12-11)
        public const int OpenListLayout = 0x7F06DA; // GameFunctions.OpenLayout, where every list window is opened: ScreenHost gives it our layout (GFX_UI §11)
        public const int CreateResult = 0xC299BE; // GameFunctions.CreateResultJob, its only call, in the step after an expedition (exe+0xC29340): ResultScreenHost (game 1.03.3, static read 2026-12-27, GFX_UI §11)
        public const int SideMenuTitle = 0x973258; // GameFunctions.SetPartText, where the dialogues' side menu writes its title: SideMenuRepository (game 1.03.3)
        public const int SideMenuStatusTitle = 0x973295; // GameFunctions.SetPartText, the side menu's second title field (game 1.03.3)
        public const int SideMenuTitleLookup = 0x973241; // GameFunctions.FindWindowPart, where the side menu looks its title up, under the same clip as our summary field (game 1.03.3)
        public const int ListWindowUpdate = 0x973729; // GameFunctions.UpdateListWindow, in the update of the dialogues' side menu (CSEventListDialog): ScreenHost (GFX_UI §11)
        public const int ChooseListRow = 0x7F0F7D; // GameFunctions.ChooseListRow, when the player presses a row (not when the cursor only moves to it): ScreenHost (GFX_UI §11)
        public const int FeUpdate = 0x7B5DD4; // GameFunctions.FeUpdate, its only direct call (in the menu update): ToastRepository shows toasts from here (game 1.03.3, static read 2026-12-11, MEMORY_MAP §13)
        public const int HudUpdate = 0x9AD36E; // GameFunctions.HudUpdate, its only direct call: HudTimerRepository (game 1.03.3, static read 2026-12-26, MEMORY_MAP §20)
        public const int RespawnFileWait = 0x5CB5F4; // FileQueueIdle, in the death respawn's first wait (ResLoadEnd); RespawnRepository (game 1.03.3, static read 2026-12-12, MEMORY_MAP §17)
        public const int RespawnWorldWait = 0x5CBB73; // WorldReady, in the death respawn's second wait (StableAllEnd) (MEMORY_MAP §17)
        public const int KillRuneCredit = 0x3DE800; // RuneCredit, in the death credit: the dying character's runes to the local player (MEMORY_MAP §21)
        public const int KillingHit = 0x43C11C; // CharacterOfModule, in the hit function exe+0x43BE60, reached only when a hit with damage and an attacker left the victim at HP <= 0; rbx = the attacker's handle; next it is stored at the victim's +0x198 (MEMORY_MAP §21)
        public const int AiHostPlayer = 0x272546; // GameFunctions.IsInParty, where an AI asks for "the host player"; rbx = the AI: BotRepository (MEMORY_MAP §42, game 1.03.3)
        public const int ClockDamage = 0x430FE9; // GameFunctions.ControlsCharacter, where the Duchess's clock is about to take HP (exe+0x430F50); rbx = the target's damage module: DuchessRepository (MEMORY_MAP §40, game 1.03.3)
        public const int MessageRuneCredit = 0x51DC0B; // RuneCredit, in the received-messages loop: runes for an enemy not loaded on this game (MEMORY_MAP §21)
    }

    /// <summary>
    /// One entry of the item vector GameFunctions.ItemDrop takes, built by GameFunctions.ItemDropEntry (MEMORY_MAP §24).
    /// </summary>
    public static class ItemDropEntry
    {
        public const int Size = 0x50;
    }

    /// <summary>
    /// A placed map marker's record (what every game receives when a player places one).
    /// </summary>
    public static class MarkerRecord
    {
        public const int OwnerMapId = 0x02; // u16: the map id of the player who placed it (PlayerGameData.MapId)
    }

    /// <summary>
    /// Also known as "CSGaitemImp": a table of item instance pointers.
    /// </summary>
    public static class ItemManager
    {
        public const int FirstInstance = 0x08;
        public const int InstancesEnd = 0x19020;
    }

    /// <summary>
    /// One item instance in the ItemManager (a weapon as it was rolled).
    /// </summary>
    public static class ItemInstance
    {
        public const int Handle = 0x08;
        public const int CustomWeaponRow = 0x18; // EquipParamCustomWeapon row, -1 = none
        public const int Skill = 0x1C; // SwordArtsParam row, -1 = the weapon's default skill
        public const int Spell1 = 0x2C; // Magic row of a seal or staff, -1 = the weapon's default spells
        public const int Spell2 = 0x30; // Magic row of a seal or staff, -1 = the weapon's default spells
    }

    /// <summary>
    /// The loaded params: one entry per param table.
    /// </summary>
    public static class ParamRepository
    {
        public const int EntrySize = 0x48;
        public const int IsLoaded = 0x80;
        public const int Resource = 0x88;
        public const int FileHolder = 0x80; // inside the resource, and again inside the holder to reach the file
        public const int FileSize = -0x10; // before the file start
        public const int RowCount = -0x0C; // before the file start
        public const int RowEntrySize = 0x08; // sorted { int id, int row } after the file, aligned to 16
        public const int EquipParamWeapon = 0x00;
        public const int RowDataTable = 0x48; // inside the file: one entry per row, the row data offset (u64) at its start
        public const int RowDataEntrySize = 0x18;
        public const int ReinforceParamWeapon = 0x04;
        public const int EquipParamCustomWeapon = 0x9E;

        public const int WeaponReinforceTypeId = 0xDA; // EquipParamWeapon.reinforceTypeId (s16): the set of ReinforceParamWeapon rows, type + level
    }

    /// <summary>
    /// One MultiPlayCorrectionParam row: the SpEffect an enemy gets for the session size (MEMORY_MAP §19).
    /// </summary>
    public static class MultiPlayCorrectionRow
    {
        public const int Client1SpEffect = 0x04; // s32: 2 players in the session
        public const int Client2SpEffect = 0x08; // s32: 3 players
        public const int Client3SpEffect = 0x0C; // s32: 4 players; -1 in every row of 1.03.3
    }

    /// <summary>
    /// One SpEffectParam row (MEMORY_MAP §19).
    /// </summary>
    public static class SpEffectRow
    {
        public const int MaxHpRate = 0x10; // f32: max HP multiplier
    }

    /// <summary>
    /// Also known as "PlayerGameData": what the player carries.
    /// </summary>
    public static class PlayerGameData
    {
        public const int MapId = 0x08; // the id a placed map marker names its owner by (MarkerRecord.OwnerMapId)
        public const int MaxHp = 0x14;
        public const int Level = 0x68;
        public const int Name = 0x9C; // 16 UTF-16 units, the character's name; every game holds it for every player it loaded (MEMORY_MAP §5)
        public const int Hero = 0xC7; // 1 byte, the Nightfarer's number (HeroParam row); the party bar picks its portrait from it (game 1.03.3, MEMORY_MAP §5)
        public const int Runes = 0x6C; // the rune count the HUD shows at the top right
        public const int LevelReached = 0x10C; // what weapon skills check their level requirement against (SetLevel leaves it)
        public const int Equipment = 0x1D8; // "EquipGameData": what the game functions take
        public const int WeaponInventoryIndices = 0x1E0; // 24 bytes = 6 x u32 (uint) in slot order 0 to 5 = L1 R1 L2 R2 L3 R3 (L/R = left/right hand, 1-3 = that hand's 1st/2nd/3rd weapon)
        public const int WeaponHandles = 0x28C; // 24 bytes = 6 x u32 (uint)
        public const int WeaponIds = 0x30C; // 24 bytes = 6 x u32 (uint)
        public const int InventoryCount = 0x3B8;
        public const int InventoryCapacity = 0x3BC; // always 0x180, used as a layout check
        public const int Inventory = 0x3D0;
        public const int Pouch = 0x428; // 18 x PouchEntry
    }

    /// <summary>
    /// One entry of the PlayerGameData inventory.
    /// </summary>
    public static class InventoryEntry
    {
        public const int Size = 0x14;
        public const int Handle = 0x00;
        public const int ItemId = 0x04;
        public const int Quantity = 0x08;
    }

    /// <summary>
    /// One quick item slot in the pouch.
    /// </summary>
    public static class PouchEntry
    {
        public const int Size = 0x08;
        public const int Handle = 0x00;
        public const int InventoryIndex = 0x04;
    }

    /// <summary>
    /// Also known as "CSEventFlagMan"
    /// </summary>
    public static class EventFlagManager
    {
        public const int Divisor = 0x1C; // flags per group (1000): group = flag / divisor
        public const int BlockSize = 0x20;
        public const int BlockCount = 0x24;
        public const int Blocks = 0x28;
        public const int TreeHead = 0x38;
        public const int TreeSize = 0x40;
    }

    /// <summary>
    /// Not really a game class library but it's used with the EventFlagManager 
    /// Anyways, shoutout to Chain's fromsoftware-rs (Elden Ring) for the values for both EventFlagManager 
    /// and EventFlagTreeNode
    /// </summary>
    public static class EventFlagTreeNode
    {
        public const int Parent = 0x08; 
        public const int Left = 0x00; // child with a smaller group
        public const int Right = 0x10; // child with a bigger group
        public const int IsEnd = 0x19;
        public const int Group = 0x20;
        public const int LocationMode = 0x28; // 1 = block index into Blocks, 2 = the block own address
        public const int Location = 0x30;
    }

    /// <summary>
    /// Also known as "WorldChrMan"
    /// </summary>
    public static class WorldCharacterManager
    {
        public const int LocalPlayer = 0x174E8; // this game's own player, null while none is loaded (MEMORY_MAP §21, game 1.03.3)
        public const int PlayerListCapacity = 0x9A50;
        public const int PlayerListEntries = 0x9A58;
        public const int PlayerListEntrySize = 0x10;
        public const int CompanionListCapacity = 0x9B00; // the characters that belong to a player: the Executor's beast, the Revenant's family (MEMORY_MAP §39)
        public const int CompanionListEntries = 0x9B08; // same entries as the player list
        public const int BotList = 0x9AF0; // the companion list itself, as GameFunctions.CreateCharacter takes it: its first 20 places are the game's AI Nightfarers' (MEMORY_MAP §18, §42)
        public const int CharacterOwners = 0x17530; // pointer to which game of the session plays each character (MEMORY_MAP §42)
        public const int CharacterLists = 0x170B8; // pointers to the lists with every character of the game, see CharacterList (MEMORY_MAP §15, game 1.03.3)
        public const int CharacterListCount = 0x85;
    }

    /// <summary>
    /// [WorldCharacterManager + CharacterOwners]: which game of the session plays each character, by character list (MEMORY_MAP §42, game 1.03.3).
    /// </summary>
    public static class CharacterOwnerTable
    {
        public const int GroupCount = 0x08; // i32
        public const int Groups = 0x10; // a pointer to a CharacterOwnerGroup per character list, 0 = none
    }

    /// <summary>
    /// The owners of the characters of one list (MEMORY_MAP §42, game 1.03.3).
    /// </summary>
    public static class CharacterOwnerGroup
    {
        public const int CharacterCount = 0x10; // i32
        public const int Flags = 0x18; // pointer to a u32 per character, see the two bits below
        public const uint KnownBit = 1; // some game of the session plays it
        public const uint PlayedHereBit = 2; // this game does
    }

    /// <summary>
    /// A character's place in its list, what Character.ListEntry points to (MEMORY_MAP §42).
    /// </summary>
    public static class CharacterListEntry
    {
        public const int LoadStep = 0x08; // u8: 0 nothing loaded, 1 to 3 loading, 4 in the game, 5 leaving
        public const int WantedStep = 0x09; // u8: 0, 2 (load the files only) or 4, set by the game every frame
    }

    /// <summary>
    /// Also known as "ChrSet": a list of characters, with the same entries as the player list (MEMORY_MAP §15, §18).
    /// </summary>
    public static class CharacterList
    {
        public const int Capacity = 0x10; // u32
        public const int Entries = 0x18; // pointer
    }

    /// <summary>
    /// Also known as "ChrIns": any character, player or enemy
    /// </summary>
    public static class Character
    {
        public const int Handle = 0x08;
        public const int ListEntry = 0x18; // pointer to the character's own place in its list; what the AI keeps of a target (MEMORY_MAP §42)
        public const int MapId = 0x38; // the map id, e.g. the Arena map m13_20_00_00 = 0x0D140000 (MEMORY_MAP §27, §31)
        public const int Type = 0x70;
        public const int Team = 0x74;
        public const int SessionId = 0x78;
        public const int Modules = 0x1B8;
        public const int Birthplace = 0x80; // a bot's: 3 f32, where it was created, in the physics frame. The games send positions from here (MEMORY_MAP §42, 1.03.3)
        public const int GridOrigin = 0x80;
        public const int DowningAttacker = 0x198; // u64 handle of the attacker whose hit took the HP to 0 (stored by exe+0x43C121; MEMORY_MAP §21)
        public const int LastAttacker = 0x1A0; // u64 handle of whoever hit this character last; only valid on the victim's own game (MEMORY_MAP §7, §21)
        public const int ControlFlags = 0x550; // u8, see the two bits below (MEMORY_MAP §33)
        public const byte NoActions = 0x10; // the pad and keyboard start no attack, dodge, jump or item
        public const byte NoMovement = 0x20; // nor move the character
        public const int CreatedByBotManager = 0x1F8; // u8 bits, see the one below
        public const byte BotManagerBit = 0x40; // set by the game's bot manager on each bot it creates (what it changes: UNKNOWN, MEMORY_MAP §42)
        public const int CompanionMarks = 0x1F9; // u8 bits, see the one below
        public const byte CompanionBit = 0x40; // a player's companion: a game does not claim it from the game that plays it, unless MayClaimBit is set too (exe+0x4EDC00, game 1.03.3, MEMORY_MAP §42)
        public const int ClaimMarks = 0x1F7; // u8 bits, see the one below
        public const byte MayClaimBit = 0x10; // the game sets it on its own companions only
        public const int LoadState = 0x1F6; // u8 bits, see the one below
        public const byte BodyLoadedBit = 0x40; // the last step of the loading sets it (exe+0x3C7A65): only then there is a body to draw (MEMORY_MAP §42)
        public const int Flags = 0x1F0; // 12 bytes of bits, the two above among them; for the log
        public const int LoadReasons = 0x1D8; // u32 bits: what allows the body to load (exe+0x3E1570, MEMORY_MAP §42); for the log
        public const int LoadsWithin = 0x1D0; // f32, metres squared from this game's own player: nearer the body loads; -1 = as the character's param says (exe+0x3D3400, MEMORY_MAP §42)
        public const int UnloadsBeyond = 0x1D4; // f32, the same for a loaded body: farther it is taken away
        public const int UpdateRate = 0xB8; // i32, meaning UNKNOWN: -2 also on a bot that walks (MEMORY_MAP §42); for the log
        public const int Opacities = 0x268; // 6 x f32 multiplied into the opacity of the body (exe+0x66BE60, MEMORY_MAP §41, §42)
    }

    /// <summary>
    /// Also known as "PlayerIns": what a player has on top of Character. The exe builds players and enemies from the same
    /// ChrIns constructor, and the fields of each start at 0x5A0 (constructors exe+0x3C6130, exe+0x6667F0, exe+0x4D9310).
    /// </summary>
    public static class Player
    {
        public const int Session = 0x5D0;
        public const int GameData = 0x5A0; // PlayerGameData
        public const int Controller = 0x5A8; // what moves the character: the pad, the network or the AI (AiController, MEMORY_MAP §42)
        public const int MapLocation = 0x5F0; // the object that holds the map id and the tile-local position (CharacterMapLocation; MEMORY_MAP §32)
        public const int CombatState = 0x710; // u8: 0 normal, 1 downed (HP 0, waiting for a revive), 2 getting up after a revive (MEMORY_MAP §6)
        public const int ReviveBar = 0x714; // f32 left to fill; hits empty it and the player gets up (MEMORY_MAP §6)
        public const int BleedOutClock = 0x718; // f32 seconds left; the player dies at 0 (MEMORY_MAP §6)
        public const int BleedOutPause = 0x71C; // f32: set ~3.5 by a hit; the clock is frozen while above 0 (MEMORY_MAP §6)
        public const int Reviver = 0x728; // u64 handle of the player whose hit emptied the revive bar; all-ones when none (MEMORY_MAP §6)
        public const int ReviveDone = 0x732; // u8 "revive completed", set by the revival animation; read by GameFunctions.ReviveCheck (MEMORY_MAP §6)
    }

    /// <summary>
    /// The controller of a character the game's AI plays (Executable.AiControllerClassTable, MEMORY_MAP §42, game 1.03.3).
    /// </summary>
    public static class AiController
    {
        public const int Ai = 0xC0; // pointer, see Ai; null until the character is loaded
    }

    /// <summary>
    /// The game's AI of one character (MEMORY_MAP §42, game 1.03.3). Its script asks for the order on every decision, at most 2 s apart.
    /// </summary>
    public static class Ai
    {
        public const int Order = 0xC45C; // f32: 0 = none, 10 = go to the destination and nothing else (script 030000_logic)
        public const int OrderChanged = 0xC46C; // u32 bits, bit 0 = Order is new: the AI drops what it is doing
        public const int Destination = 0xDBA0; // f32 x, y, z, 1 in the physics frame; the game moves it along when that frame moves
    }

    /// <summary>
    /// What GameFunctions.CreateCharacter is asked to create (MEMORY_MAP §18, §42, game 1.03.3).
    /// </summary>
    public static class CharacterRequest
    {
        public const int Size = 0xC8;
        public const int Position = 0x00; // f32 x, y, z, 1 in the physics frame
        public const int Facing = 0x14; // f32 radians around the vertical axis
        public const int Scales = 0x20; // 8 x f32, all 1
        public const int NpcParam = 0x40; // i32
        public const int NpcThink = 0x44; // i32: the AI
        public const int CharaInit = 0x48; // i32: the Nightfarer with weapons and level; negative = an enemy instead
        public const int ModelName = 0x60; // utf-16 pointer, only read during the call
    }

    /// <summary>
    /// [Player+MapLocation]: what exe+0x66B7C0 / exe+0x66B800 read for an item drop (game 1.03.3, MEMORY_MAP §32). The map id is
    /// the small tile 0x3CXXYYV0 (m60_XX_YY_V0) on the island; the position is relative to that tile's centre.
    /// </summary>
    public static class CharacterMapLocation
    {
        public const int LocalPosition = 0x50; // f32 x, y, z
        public const int MapId = 0x5C; // u32
    }

    /// <summary>
    /// Player session object, for now identified through SeamlessCoop as (vtable exe+0x2CA4A10)
    /// </summary>
    public static class CharacterSession
    {
        public const int SteamId = 0x08;
    }

    /// <summary>
    /// The character's module list: a plain row of pointers, no class (so no name in the exe).
    /// Elden Ring modders call it "ChrModules".
    /// </summary>
    public static class CharacterModule
    {
        public const int Data = 0x00; // Not really used at all but it exists so we have it here to remember it makes part of the list.
        public const int Event = 0x58; // the animation the game asks of the character (MEMORY_MAP §42)
        public const int Physics = 0x68;
        public const int Gauges = 0x148; // the ultimate art and skill charge
    }

    /// <summary>
    /// The ultimate art and skill charge of a character (the HUD reads it from here).
    /// </summary>
    public static class CharacterGauges
    {
        public const int UltimateCharge = 0x14; // float: the charge now
        public const int UltimateNeeded = 0x18; // float: the charge a full gauge holds
    }

    /// <summary>
    /// Also knwon as "CSChrDataModule"
    /// </summary>
    public static class CharacterDataModule
    {
        public const int Hp = 0x140;
        public const int MaxHp = 0x144;
    }

    /// <summary>
    /// The object behind the action scripts' env(id) calls (the player's c0000.hks asks the engine its values through it).
    /// </summary>
    public static class ScriptEnvironment
    {
        public const int Switch = 0x10; // function pointer every env(id) call tail-jumps to; data, so it can be swapped (MEMORY_MAP §14)
    }

    /// <summary>
    /// Also known as "CSChrPhysicsModule"
    /// </summary>
    public static class CharacterPhysicsModule
    {
        public const int Position = 0x70;
        public const int Orientation = 0x50; // quaternion x, y, z, w; standing up it is a rotation about y (the heading)
        public const int OnGround = 0x92; // u8: 1 standing, 0 falling; also 1 during a hawk ride (MEMORY_MAP §8, T-028 runs 3 and 4)
    }
}
