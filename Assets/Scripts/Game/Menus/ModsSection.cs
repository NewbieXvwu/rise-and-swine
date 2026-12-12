using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.ModLoader;
using RiseAndSwine.Online;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace RiseAndSwine.Menus
{
	// The Mods page of DesktopSettingsPanel: what this run loaded, whether the next
	// start loads mods, and the installed mods with a switch each. Every change edits
	// profiles/ only and applies at the next start (see the mod loader note), so the
	// page says when a restart is needed. It reads mods/ only while the panel is open.
	//
	// The panel keeps one instance and calls Build on each rebuild, so a choice made
	// on the page (how a new profile starts) survives the rebuild a switch causes.
	internal sealed class ModsSection
	{
		public ModsSection(Action rebuild)
		{
			m_rebuild = rebuild;
		}

		public void Build(VisualElement parent, UiTheme theme, int languageIndex)
		{
			m_theme = theme;
			m_lang = languageIndex;
			if (Application.platform == RuntimePlatform.WebGLPlayer || IsCaptureSample(CaptureSample.Web))
			{
				// No folder a player can put files in, and nothing accepts a manifest.
				parent.Add(Note(T("web")));
				return;
			}
			ModsPageModel model = SampleModel() ?? ModsPage.Read(ModLoaderRuntime.Session, ModLoaderCapabilities.CodeMods);
			if (model == null)
			{
				parent.Add(Note(T("automation")));
				return;
			}
			if (model.Session.IsBlocked)
			{
				AddBlocked(parent, model);
			}
			parent.Add(Note(SessionText(model.Session)));
			AddModsSwitch(parent, model);
			AddModList(parent, model);
			if (model.RestartNeeded)
			{
				AddRestart(parent);
			}
		}

		private void AddBlocked(VisualElement parent, ModsPageModel model)
		{
			VisualElement card = Card();
			card.Add(UiControls.Title(m_theme, T("blocked"), m_theme.titleSize, s_yellow));
			card.Add(Text(T("blocked_d")));
			if (!string.IsNullOrEmpty(model.Session.BlockMessage))
			{
				// The loader's own reason: a file, a key or a mod ID, so it stays as written.
				const float reasonTopMargin = 6f;
				Label reason = Text(model.Session.BlockMessage);
				reason.style.marginTop = reasonTopMargin;
				card.Add(reason);
			}
			VisualElement buttons = ButtonRow();
			buttons.Add(Button(T("turn_off"), delegate ()
			{
				Report(ModsPage.TurnModsOff(model.Session.SaveRoot));
			}));
			if (model.Session.HadCrashMarker && !string.IsNullOrEmpty(model.Session.ProfileName))
			{
				buttons.Add(Button(T("try_again"), delegate ()
				{
					if (!ModsPage.TryAgain(model.Session.SaveRoot, model.Session.ProfileName, out string error))
					{
						Debug.LogError("[ModLoader] " + error);
					}
					m_rebuild();
				}));
			}
			card.Add(buttons);
			parent.Add(card);
		}

		private void AddModsSwitch(VisualElement parent, ModsPageModel model)
		{
			string saveRoot = model.Session.SaveRoot;
			if (model.Profile == null)
			{
				// The profile is made when mods are first turned on; this picks how.
				UiControls.Segmented creation = new UiControls.Segmented(m_theme, new string[] { T("copy"), T("blank") }, m_copyProgress ? 0 : 1, delegate (int i)
				{
					m_copyProgress = i == 0;
				});
				parent.Add(UiControls.Row(m_theme, T("new_profile"), T("new_profile_d"), creation));
			}
			parent.Add(UiControls.Row(m_theme, T("mods_on"), T("mods_on_d"), new UiControls.Switch(m_theme, model.ModsOnAtNextStart, delegate (bool on)
			{
				if (on)
				{
					ModProfileCreationMode mode = m_copyProgress ? ModProfileCreationMode.CopyFromVanilla : ModProfileCreationMode.Blank;
					Report(ModsPage.TurnModsOn(saveRoot, model.ProfileName, mode, InstallId.TryGetExistingVanillaInstallId()));
				}
				else
				{
					Report(ModsPage.TurnModsOff(saveRoot));
				}
			})));
		}

		private void AddModList(VisualElement parent, ModsPageModel model)
		{
			if (model.Mods.Count == 0)
			{
				parent.Add(Note(T("none") + "\n" + ModProfileStore.GetModsDirectory(model.Session.SaveRoot)));
			}
			foreach (ModsPageEntry mod in model.Mods)
			{
				string title = mod.Name + (mod.Version != null ? "  " + mod.Version : string.Empty);
				string description = T(mod.IsCodeMod ? "code" : "data") + " · " + StateText(mod);
				if (mod.Reason != null)
				{
					description += "\n" + mod.Reason;
				}
				// A mod that cannot load here keeps its switch only while it is ticked, so
				// the player can untick it; mods are picked in the profile once it exists.
				bool switchable = model.Profile != null && (mod.IsEnabled || mod.State == ModEntryState.Off);
				VisualElement control = null;
				if (switchable)
				{
					string modId = mod.Id;
					control = new UiControls.Switch(m_theme, mod.IsEnabled, delegate (bool on)
					{
						Report(ModsPage.SetModEnabled(model.Session.SaveRoot, model.ProfileName, modId, on));
					});
				}
				parent.Add(UiControls.Row(m_theme, title, description, control));
			}
			if (DeviceInfo.IsDesktop)
			{
				string modsDirectory = ModProfileStore.GetModsDirectory(model.Session.SaveRoot);
				VisualElement buttons = ButtonRow();
				buttons.Add(Button(T("open_folder"), delegate ()
				{
					System.IO.Directory.CreateDirectory(modsDirectory);
					Application.OpenURL(new Uri(modsDirectory).AbsoluteUri);
				}));
				parent.Add(buttons);
			}
		}

		private void AddRestart(VisualElement parent)
		{
			VisualElement card = Card();
			card.Add(UiControls.Title(m_theme, T("restart"), m_theme.titleSize, s_yellow));
			if (DeviceInfo.IsDesktop)
			{
				VisualElement buttons = ButtonRow();
				buttons.Add(Button(T("quit"), Application.Quit));
				card.Add(buttons);
			}
			parent.Add(card);
		}

		private string SessionText(ModSessionInfo session)
		{
			switch (session.Kind)
			{
				case ModSessionKind.Profile:
					string creation = session.ProfileCreationMode == ModProfileCreationMode.CopyFromVanilla ? T("from_copy") : T("from_blank");
					return string.Format(T("now_profile"), session.ProfileName, creation);
				case ModSessionKind.Blocked:
					return T("now_blocked");
				default:
					return T("now_vanilla");
			}
		}

		private string StateText(ModsPageEntry mod)
		{
			switch (mod.State)
			{
				case ModEntryState.On:
					return T("state_on");
				case ModEntryState.Broken:
					return T("state_broken");
				case ModEntryState.CodeNotSupported:
					return T("state_code");
				default:
					return T("state_off");
			}
		}

		// Every change is a file edit; a failure is logged and shown on the rebuilt page
		// through what the files now say.
		private void Report(ModProfileOperationResult result)
		{
			if (!result.IsSuccess)
			{
				Debug.LogError("[ModLoader] " + result.ErrorMessage);
			}
			m_rebuild();
		}

		// --- screenshots -----------------------------------------------------------------

		// The states ScreenshotCapture shows with -rs-capture-mods. A capture runs as an
		// automation session, which never loads mods, so the page is fed a fixed model.
		internal enum CaptureSample
		{
			None = 0,
			Profile = 1,
			Blocked = 2,
			Web = 3,
		}

#if DEVELOPMENT_BUILD || UNITY_EDITOR
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_captureSample = CaptureSample.None;
		}

		private static CaptureSample s_captureSample = CaptureSample.None;

		internal static void UseCaptureSample(CaptureSample sample)
		{
			s_captureSample = sample;
		}

		private static bool IsCaptureSample(CaptureSample sample)
		{
			return s_captureSample == sample;
		}

		private static ModsPageModel SampleModel()
		{
			const string sampleRoot = "/sample/save-root";
			const string sampleProfile = "modded";
			const string brokenReason = "Mod 'oldmap' requires API ^0.1.0; this game provides 0.2.1.";
			const string blockedReason = "Mod 'slice' has an invalid localization table: Key 'NOT_A_KEY' is neither a vanilla text ID nor prefixed with 'slice:' (in 'localization/en-EN.json')";
			bool blocked = s_captureSample == CaptureSample.Blocked;
			if (s_captureSample != CaptureSample.Profile && !blocked)
			{
				return null;
			}
			var session = new ModSessionInfo(
				blocked ? ModSessionKind.Blocked : ModSessionKind.Profile,
				sampleRoot,
				sampleRoot,
				sampleProfile,
				ModProfileCreationMode.CopyFromVanilla,
				null,
				blocked ? Array.Empty<string>() : new[] { "slice" },
				null,
				blocked,
				blocked ? ModSessionBlockReason.StageOneValidationFailed : ModSessionBlockReason.None,
				blocked ? blockedReason : null,
				Array.Empty<string>());
			var profile = new ModProfileConfig(1, sampleProfile, sampleRoot, ModProfileCreationMode.CopyFromVanilla, null, new[] { "slice" }, null, null);
			var mods = new List<ModsPageEntry>
			{
				new ModsPageEntry("bigwheels", "Big Wheels", "1.2.0", false, false, ModEntryState.Off, null),
				new ModsPageEntry("oldmap", "Old Map", "0.4.0", false, false, ModEntryState.Broken, brokenReason),
				new ModsPageEntry("slice", "Slice", "0.1.0", false, true, blocked ? ModEntryState.Broken : ModEntryState.On, blocked ? blockedReason : null),
				new ModsPageEntry("turbo", "Turbo Engines", "0.3.0", true, false, ModEntryState.CodeNotSupported, null),
			};
			return new ModsPageModel(session, sampleProfile, profile, true, mods, true);
		}
#else
		private static bool IsCaptureSample(CaptureSample sample)
		{
			return false;
		}

		private static ModsPageModel SampleModel()
		{
			return null;
		}
#endif

		// --- pieces --------------------------------------------------------------------

		private static readonly Color s_yellow = new Color32(byte.MaxValue, 222, 77, byte.MaxValue);

		private VisualElement Card()
		{
			const float cardVerticalPadding = 10f;
			const float cardHorizontalPadding = 16f;
			const float cardBottomMargin = 8f;
			VisualElement card = RuntimeUi.Box();
			card.style.backgroundColor = m_theme.card;
			RuntimeUi.Radius(card, m_theme.cardRadius);
			RuntimeUi.Padding(card, cardVerticalPadding, cardHorizontalPadding);
			card.style.marginBottom = cardBottomMargin;
			card.style.flexShrink = 0f;
			return card;
		}

		private VisualElement Note(string text)
		{
			VisualElement card = Card();
			card.Add(Text(text));
			return card;
		}

		private Label Text(string text)
		{
			Label label = RuntimeUi.Text(text, m_theme.descriptionSize, m_theme.subtext);
			label.style.whiteSpace = WhiteSpace.Normal;
			return label;
		}

		private static VisualElement ButtonRow()
		{
			const float rowTopMargin = 8f;
			VisualElement row = RuntimeUi.Box();
			row.style.flexDirection = FlexDirection.Row;
			row.style.flexWrap = Wrap.Wrap;
			row.style.marginTop = rowTopMargin;
			row.style.flexShrink = 0f;
			return row;
		}

		private VisualElement Button(string text, Action onTap)
		{
			const float buttonRightMargin = 8f;
			const float buttonBottomMargin = 4f;
			const float edgeAlpha = 0.25f;
			VisualElement button = UiControls.Pill(m_theme, text, m_theme.track, new Color(0f, 0f, 0f, edgeAlpha), Color.white, onTap);
			button.style.marginRight = buttonRightMargin;
			button.style.marginBottom = buttonBottomMargin;
			return button;
		}

		// --- text ----------------------------------------------------------------------

		private string T(string key)
		{
			if (!s_strings.TryGetValue(key, out string[] translations))
			{
				Debug.LogError("ModsSection: no text for '" + key + "'");
				return key;
			}
			return translations[m_lang];
		}

		// en, zh-CN, zh-TW, ja-JP, fr-FR, de-DE, it-IT, es-ES (DesktopSettingsPanel's order).
		private static readonly Dictionary<string, string[]> s_strings = new Dictionary<string, string[]>
		{
			{ "now_vanilla", new string[] { "Now playing without mods.", "当前未加载模组。", "目前未載入模組。", "現在は MOD なしでプレイ中です。", "Partie actuelle sans mods.", "Du spielst gerade ohne Mods.", "Ora stai giocando senza mod.", "Ahora juegas sin mods." } },
			{ "now_profile", new string[] { "Now playing the mod profile \"{0}\" ({1}).", "当前使用模组档案“{0}”（{1}）。", "目前使用模組檔案「{0}」（{1}）。", "現在 MOD プロファイル「{0}」でプレイ中です（{1}）。", "Partie actuelle avec le profil de mods « {0} » ({1}).", "Du spielst gerade das Mod-Profil „{0}“ ({1}).", "Ora stai giocando con il profilo mod \"{0}\" ({1}).", "Ahora juegas con el perfil de mods «{0}» ({1})." } },
			{ "from_copy", new string[] { "started from your progress", "从你的进度复制", "從你的進度複製", "あなたの進行状況から作成", "créé à partir de ta progression", "aus deinem Spielstand erstellt", "creato dai tuoi progressi", "creado a partir de tu progreso" } },
			{ "from_blank", new string[] { "started blank", "从头开始", "從頭開始", "最初から", "créé vierge", "leer begonnen", "iniziato da zero", "empezado desde cero" } },
			{ "now_blocked", new string[] { "Mods are off for this run, and progress made now is not kept.", "本次运行未加载模组，现在的进度不会保存。", "本次執行未載入模組，現在的進度不會保存。", "今回は MOD を読み込んでいません。今の進行状況は保存されません。", "Les mods sont désactivés pour cette partie, et la progression n'est pas gardée.", "Mods sind für diese Sitzung aus, und dein Fortschritt wird nicht gespeichert.", "Le mod sono disattivate per questa sessione e i progressi non vengono salvati.", "Los mods están desactivados en esta sesión y el progreso no se guarda." } },
			{ "blocked", new string[] { "Mods could not start", "模组无法启动", "模組無法啟動", "MOD を起動できませんでした", "Les mods n'ont pas pu démarrer", "Mods konnten nicht starten", "Impossibile avviare le mod", "Los mods no se pudieron iniciar" } },
			{ "blocked_d", new string[] { "Your saves were not opened. Turn mods off, or fix the mod and try again.", "你的存档没有被打开。可以关掉模组，或修好模组后再试一次。", "你的存檔沒有被開啟。可以關閉模組，或修好模組後再試一次。", "セーブデータは開かれていません。MOD をオフにするか、MOD を直してからもう一度お試しください。", "Tes sauvegardes n'ont pas été ouvertes. Désactive les mods, ou corrige le mod et réessaie.", "Deine Spielstände wurden nicht geöffnet. Schalte Mods aus oder repariere den Mod und versuche es erneut.", "I tuoi salvataggi non sono stati aperti. Disattiva le mod, oppure correggi la mod e riprova.", "Tus partidas guardadas no se abrieron. Desactiva los mods, o corrige el mod y vuelve a intentarlo." } },
			{ "turn_off", new string[] { "Turn mods off", "关掉模组", "關閉模組", "MOD をオフにする", "Désactiver les mods", "Mods ausschalten", "Disattiva le mod", "Desactivar mods" } },
			{ "try_again", new string[] { "Try again", "再试一次", "再試一次", "もう一度試す", "Réessayer", "Erneut versuchen", "Riprova", "Reintentar" } },
			{ "mods_on", new string[] { "Play with mods", "加载模组", "載入模組", "MOD を使って遊ぶ", "Jouer avec des mods", "Mit Mods spielen", "Gioca con le mod", "Jugar con mods" } },
			{ "mods_on_d", new string[] { "Mods use their own profile; your normal saves are never touched", "模组使用独立档案，不会动你原来的存档", "模組使用獨立檔案，不會動你原來的存檔", "MOD は専用のプロファイルを使います。通常のセーブデータには触れません", "Les mods utilisent leur propre profil ; tes sauvegardes normales ne sont jamais modifiées", "Mods nutzen ein eigenes Profil; deine normalen Spielstände bleiben unberührt", "Le mod usano un profilo a parte; i salvataggi normali non vengono mai toccati", "Los mods usan su propio perfil; tus partidas normales nunca se tocan" } },
			{ "new_profile", new string[] { "New mod profile", "新建模组档案", "新建模組檔案", "新しい MOD プロファイル", "Nouveau profil de mods", "Neues Mod-Profil", "Nuovo profilo mod", "Nuevo perfil de mods" } },
			{ "new_profile_d", new string[] { "How the profile starts when you first turn mods on", "第一次加载模组时档案从哪里开始", "第一次載入模組時檔案從哪裡開始", "初めて MOD をオンにしたときのプロファイルの始め方", "Point de départ du profil la première fois que tu actives les mods", "Womit das Profil beginnt, wenn du Mods zum ersten Mal einschaltest", "Come inizia il profilo la prima volta che attivi le mod", "Cómo empieza el perfil la primera vez que activas los mods" } },
			{ "copy", new string[] { "Copy my progress", "复制我的进度", "複製我的進度", "進行状況をコピー", "Copier ma progression", "Fortschritt kopieren", "Copia i progressi", "Copiar mi progreso" } },
			{ "blank", new string[] { "Start blank", "从头开始", "從頭開始", "最初から", "Partir de zéro", "Neu beginnen", "Inizia da zero", "Empezar de cero" } },
			{ "none", new string[] { "No mods installed. Put each mod in its own folder here:", "还没有安装模组。把每个模组放进这里的单独文件夹：", "還沒有安裝模組。把每個模組放進這裡的獨立資料夾：", "MOD はインストールされていません。MOD ごとにフォルダを分けてここに置いてください：", "Aucun mod installé. Place chaque mod dans son propre dossier ici :", "Keine Mods installiert. Lege jeden Mod in einen eigenen Ordner hier:", "Nessuna mod installata. Metti ogni mod in una cartella a parte qui:", "No hay mods instalados. Pon cada mod en su propia carpeta aquí:" } },
			{ "data", new string[] { "Data mod", "数据模组", "資料模組", "データ MOD", "Mod de données", "Daten-Mod", "Mod di dati", "Mod de datos" } },
			{ "code", new string[] { "Code mod", "代码模组", "程式碼模組", "コード MOD", "Mod de code", "Code-Mod", "Mod di codice", "Mod de código" } },
			{ "state_on", new string[] { "On", "已启用", "已啟用", "オン", "Activé", "An", "Attiva", "Activado" } },
			{ "state_off", new string[] { "Off", "未启用", "未啟用", "オフ", "Désactivé", "Aus", "Disattivata", "Desactivado" } },
			{ "state_broken", new string[] { "Cannot load", "无法加载", "無法載入", "読み込めません", "Impossible à charger", "Kann nicht geladen werden", "Impossibile caricarla", "No se puede cargar" } },
			{ "state_code", new string[] { "This version of the game cannot load code mods", "这个版本的游戏不能加载代码模组", "這個版本的遊戲不能載入程式碼模組", "このバージョンのゲームではコード MOD を読み込めません", "Cette version du jeu ne peut pas charger de mods de code", "Diese Spielversion kann keine Code-Mods laden", "Questa versione del gioco non può caricare mod di codice", "Esta versión del juego no puede cargar mods de código" } },
			{ "open_folder", new string[] { "Open mods folder", "打开模组文件夹", "開啟模組資料夾", "MOD フォルダを開く", "Ouvrir le dossier des mods", "Mod-Ordner öffnen", "Apri la cartella delle mod", "Abrir la carpeta de mods" } },
			{ "restart", new string[] { "Restart the game to apply the changes.", "重启游戏后生效。", "重新啟動遊戲後生效。", "変更はゲームを再起動すると反映されます。", "Redémarre le jeu pour appliquer les changements.", "Starte das Spiel neu, um die Änderungen zu übernehmen.", "Riavvia il gioco per applicare le modifiche.", "Reinicia el juego para aplicar los cambios." } },
			{ "quit", new string[] { "Quit game", "退出游戏", "結束遊戲", "ゲームを終了", "Quitter le jeu", "Spiel beenden", "Esci dal gioco", "Salir del juego" } },
			{ "automation", new string[] { "Mods are never loaded in automated runs.", "自动化运行中从不加载模组。", "自動化執行中從不載入模組。", "自動実行では MOD を読み込みません。", "Les mods ne sont jamais chargés lors des exécutions automatisées.", "In automatisierten Läufen werden nie Mods geladen.", "Le mod non vengono mai caricate nelle esecuzioni automatiche.", "Los mods nunca se cargan en las ejecuciones automáticas." } },
			{ "web", new string[] { "The web version cannot install mods, neither data mods nor code mods.", "网页版不能安装模组，数据模组和代码模组都不行。", "網頁版不能安裝模組，資料模組和程式碼模組都不行。", "Web 版では MOD をインストールできません（データ MOD もコード MOD も）。", "La version web ne peut pas installer de mods, ni de données ni de code.", "Die Web-Version kann keine Mods installieren, weder Daten- noch Code-Mods.", "La versione web non può installare mod, né di dati né di codice.", "La versión web no puede instalar mods, ni de datos ni de código." } }
		};

		private readonly Action m_rebuild;

		private UiTheme m_theme;

		private int m_lang;

		private bool m_copyProgress = true;
	}
}
