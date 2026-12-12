using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Godot.Collections;

namespace PvZ_034_Optimizer;

public static class StartupOptimizer
{
	private sealed class LoadTarget
	{
		public string Category = "";
		public string StepName = "";
		public int StepId;
		public string RawPath = "";
		public string ResolvedPath = "";
		public string Key = "";
		public bool ExpectPackedScene;
		public System.Collections.Generic.Dictionary<string, Resource> TargetDict;
	}

	private sealed class PathBatch
	{
		public string ResolvedPath = "";
		public long StartTimestamp;
		public bool Queued;
		public readonly List<LoadTarget> Targets = new List<LoadTarget>(1);
	}

	private static readonly System.Collections.Generic.Dictionary<string, string> ExactServerMessages = new System.Collections.Generic.Dictionary<string, string>(StringComparer.Ordinal)
	{
		["分享码无效或已过期"] = "Код обмена недействителен или устарел",
		["分享码无效"] = "Неверный код обмена",
		["分享码已过期"] = "Срок действия кода обмена истёк",
		["分享码已失效"] = "Код обмена больше недействителен",
		["分享码不存在"] = "Код обмена не найден",
		["分享码不能为空"] = "Введите код обмена",
		["缺少分享码"] = "Код обмена не указан",
		["请输入分享码"] = "Введите код обмена",
		["请输入4位分享码"] = "Введите 4-значный код обмена",
		["分享码格式错误"] = "Неверный формат кода обмена",
		["分享码格式无效"] = "Неверный формат кода обмена",
		["分享码已被使用"] = "Код обмена уже использован",
		["分享码已使用"] = "Код обмена уже использован",
		["分享码错误"] = "Ошибка кода обмена",
		["存档分享失败"] = "Не удалось поделиться сохранением",
		["分享失败"] = "Не удалось поделиться сохранением",
		["获取存档失败"] = "Не удалось загрузить сохранение",
		["获取失败"] = "Не удалось загрузить данные",
		["存档大小超出限制"] = "Размер сохранения превышает лимит",
		["存档过大"] = "Файл сохранения слишком велик",
		["文件过大"] = "Файл слишком велик",
		["数据过大"] = "Данные слишком велики",
		["上传文件过大"] = "Загружаемый файл слишком велик",
		["存档格式无效"] = "Неверный формат сохранения",
		["数据格式无效"] = "Неверный формат данных",
		["数据格式错误"] = "Неверный формат данных",
		["格式错误"] = "Неверный формат",
		["数据损坏"] = "Данные повреждены",
		["存档损坏"] = "Файл сохранения повреждён",
		["解压失败"] = "Ошибка распаковки данных",
		["请求过于频繁，请稍后再试"] = "Слишком много запросов, попробуйте позже",
		["操作过于频繁，请稍后再试"] = "Слишком частые запросы, попробуйте позже",
		["请求过于频繁"] = "Слишком много запросов",
		["操作过于频繁"] = "Слишком частые действия",
		["请求太频繁"] = "Слишком много запросов",
		["请勿频繁操作"] = "Не нажимайте слишком часто",
		["请求参数错误"] = "Некорректные параметры запроса",
		["参数错误"] = "Ошибка параметров",
		["参数无效"] = "Неверные параметры",
		["缺少参数"] = "Отсутствуют параметры",
		["缺少必要参数"] = "Отсутствуют обязательные параметры",
		["服务器内部错误"] = "Внутренняя ошибка сервера",
		["服务器异常"] = "Ошибка сервера",
		["服务器错误"] = "Ошибка сервера",
		["系统繁忙，请稍后再试"] = "Сервер перегружен, попробуйте позже",
		["服务器繁忙，请稍后再试"] = "Сервер перегружен, попробуйте позже",
		["系统错误"] = "Системная ошибка",
		["未找到"] = "Не найдено",
		["不存在"] = "Не существует",
		["记录不存在"] = "Запись не найдена",
		["数据不存在"] = "Данные не найдены",
		["无权限"] = "Нет доступа",
		["权限不足"] = "Недостаточно прав",
		["未授权"] = "Требуется авторизация",
		["网络错误"] = "Ошибка сети",
		["连接超时"] = "Время подключения истекло",
		["请求超时"] = "Время ожидания запроса истекло",
		["未知错误"] = "Неизвестная ошибка",
		["您的星星不足"] = "Недостаточно звёзд",
		["您已经兑换该植物"] = "Вы уже обменяли это растение",
		["您已完成关卡"] = "Вы уже прошли этот уровень",
		["通关结果保存失败，确认后重试。"] = "Не удалось сохранить результат. Нажмите ОК для повтора.",
		["请输入存档名称"] = "Введите название сохранения",
		["Android 上的 Mod 状态修改将在重启游戏后生效"] = "Изменение состояния модов на Android вступит в силу после перезапуска игры"
	};

	private static readonly (string Cn, string Ru)[] OrderedPhraseReplacements = new (string, string)[]
	{
		("分享码无效或已过期", "Код обмена недействителен или устарел"),
		("请求过于频繁，请稍后再试", "Слишком много запросов, попробуйте позже"),
		("操作过于频繁，请稍后再试", "Слишком частые запросы, попробуйте позже"),
		("服务器繁忙，请稍后再试", "Сервер перегружен, попробуйте позже"),
		("系统繁忙，请稍后再试", "Сервер перегружен, попробуйте позже"),
		("请稍后再试", "попробуйте позже"),
		("分享码不存在", "Код обмена не найден"),
		("分享码已过期", "Срок действия кода обмена истёк"),
		("分享码已失效", "Код обмена недействителен"),
		("分享码无效", "Неверный код обмена"),
		("或已过期", "или устарел"),
		("已过期", "срок действия истёк"),
		("已失效", "недействителен"),
		("分享码", "Код обмена"),
		("服务器内部错误", "Внутренняя ошибка сервера"),
		("服务器错误", "Ошибка сервера"),
		("参数错误", "Ошибка параметров"),
		("格式错误", "Неверный формат"),
		("数据无效", "Неверные данные"),
		("未知错误", "Неизвестная ошибка"),
		("不存在", "не найден"),
		("无效", "недействителен"),
		("失败", "ошибка"),
		("存档", "сохранение"),
		("您的金币不足", "Недостаточно монет"),
		("至少需要", "Требуется минимум "),
		("金币入场", " монет для входа"),
		("金币", " монет"),
		("您的星星不足", "Недостаточно звёзд")
	};

	private static readonly Regex OuterBbTagRegex = new Regex("^(\\s*(?:\\[[A-Za-z0-9_=\\-#]+\\]\\s*)+)(.*?)((?:\\s*\\[/[A-Za-z0-9_]+\\])+\\s*)$", RegexOptions.Compiled | RegexOptions.Singleline);

	private const string VisualAtlasPath = "res://addons/AdobeAnimateEditor/GeneratedAtlas/AdobeAnimateVisualTextureArray.png";

	private const string PoseAtlasPath = "res://addons/AdobeAnimateEditor/GeneratedAtlas/AdobeAnimateGpuPoseTextureArray.exr";

	private const ulong ProgressThrottleUsec = 33000uL;

	private const long FrameBudgetMs = 35L;

	private static bool _runtimeInitialized;

	private static bool _vsyncCaptured;

	private static DisplayServer.VSyncMode _savedVsyncMode = DisplayServer.VSyncMode.Disabled;

	private static bool _atlasVisualQueued;

	private static bool _atlasPoseQueued;

	public static bool ContainsCjk(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		foreach (char c in text)
		{
			if (c >= '\u4e00' && c <= '\u9fff')
			{
				return true;
			}
		}
		return false;
	}

	public static string TranslateRuntimeText(string text)
	{
		if (!ContainsCjk(text))
		{
			return text;
		}
		string key = text.Trim();
		if (ExactServerMessages.TryGetValue(key, out var value))
		{
			return value;
		}
		Match match = OuterBbTagRegex.Match(text);
		if (match.Success)
		{
			string text2 = TranslateRuntimeCore(match.Groups[2].Value);
			return match.Groups[1].Value + text2 + match.Groups[3].Value;
		}
		return TranslateRuntimeCore(text);
	}

	private static string TranslateRuntimeCore(string core)
	{
		string key = core.Trim();
		if (ExactServerMessages.TryGetValue(key, out var value))
		{
			return value;
		}
		string text = core;
		for (int i = 0; i < OrderedPhraseReplacements.Length; i++)
		{
			var (text2, newValue) = OrderedPhraseReplacements[i];
			if (text.Contains(text2, StringComparison.Ordinal))
			{
				text = text.Replace(text2, newValue, StringComparison.Ordinal);
			}
		}
		return text;
	}

	public static void InitRuntime(bool suppressVsync = false)
	{
		_runtimeInitialized = true;
		if (!suppressVsync || _vsyncCaptured || string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase))
		{
			return;
		}
		try
		{
			_savedVsyncMode = DisplayServer.WindowGetVsyncMode();
			_vsyncCaptured = true;
			if (_savedVsyncMode != DisplayServer.VSyncMode.Disabled)
			{
				DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
			}
		}
		catch
		{
		}
	}

	public static void RestoreVsync()
	{
		if (!_vsyncCaptured)
		{
			return;
		}
		_vsyncCaptured = false;
		try
		{
			if (!string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase))
			{
				DisplayServer.WindowSetVsyncMode(_savedVsyncMode);
			}
		}
		catch
		{
		}
	}

	public static void OnResourceManagerReady(ResourceManager rm)
	{
		InitRuntime(suppressVsync: true);
	}

	public static void BeginGameplayAtlasPreloadFast(ResourceManager rm)
	{
		if (rm == null)
		{
			return;
		}
		rm.RequireMainThread("BeginGameplayAtlasPreloadFast");
		if (rm.AreGameplayAtlasesReady || rm._gameplayAtlasLoadState == ResourceManager.GameplayAtlasLoadState.Failed)
		{
			return;
		}
		if (!_atlasVisualQueued && !_atlasPoseQueued && rm._gameplayAtlasLoadState == ResourceManager.GameplayAtlasLoadState.NotStarted)
		{
			rm._gameplayAtlasLoadError = string.Empty;
			rm._adobeAnimateVisualTextureArray = null;
			rm._adobeAnimateGpuPoseTextureArray = null;
			rm._gameplayAtlasLoadStartedUsec = Time.GetTicksUsec();
			rm._gameplayAtlasVisualReadyUsec = 0uL;
			rm._gameplayAtlasPoseReadyUsec = 0uL;
		}
		if (!_atlasVisualQueued)
		{
			if (!RequestAtlas(VisualAtlasPath))
			{
				rm.FailGameplayAtlasLoad("Visual Texture2DArray request failed: " + VisualAtlasPath);
				return;
			}
			_atlasVisualQueued = true;
		}
		if (!_atlasPoseQueued)
		{
			if (!RequestAtlas(PoseAtlasPath))
			{
				rm.FailGameplayAtlasLoad("Pose Texture2DArray request failed: " + PoseAtlasPath);
				return;
			}
			_atlasPoseQueued = true;
		}
		if (rm._gameplayAtlasLoadState == ResourceManager.GameplayAtlasLoadState.NotStarted)
		{
			rm._gameplayAtlasLoadState = ResourceManager.GameplayAtlasLoadState.LoadingVisual;
		}
	}

	private static bool RequestAtlas(string path)
	{
		if (string.IsNullOrWhiteSpace(path) || !ResourceLoader.Exists(path))
		{
			return false;
		}
		Error error = ResourceLoader.LoadThreadedRequest(path, "", useSubThreads: false, ResourceLoader.CacheMode.Reuse);
		ResourceLoader.ThreadLoadStatus threadLoadStatus = ResourceLoader.LoadThreadedGetStatus(path);
		if (error != Error.Ok && threadLoadStatus != ResourceLoader.ThreadLoadStatus.InProgress)
		{
			return threadLoadStatus == ResourceLoader.ThreadLoadStatus.Loaded;
		}
		return true;
	}

	public static void PumpGameplayAtlasPreloadFast(ResourceManager rm)
	{
		if (rm == null)
		{
			return;
		}
		ResourceManager.GameplayAtlasLoadState gameplayAtlasLoadState = rm._gameplayAtlasLoadState;
		if (gameplayAtlasLoadState != ResourceManager.GameplayAtlasLoadState.LoadingVisual && gameplayAtlasLoadState != ResourceManager.GameplayAtlasLoadState.LoadingPose)
		{
			return;
		}
		if (!GodotObject.IsInstanceValid(rm._adobeAnimateVisualTextureArray))
		{
			ResourceLoader.ThreadLoadStatus threadLoadStatus = ResourceLoader.LoadThreadedGetStatus(VisualAtlasPath);
			switch (threadLoadStatus)
			{
			case ResourceLoader.ThreadLoadStatus.Loaded:
			{
				TextureLayered textureLayered = ResourceLoader.LoadThreadedGet(VisualAtlasPath) as TextureLayered;
				if (!GodotObject.IsInstanceValid(textureLayered) || !textureLayered.GetRid().IsValid)
				{
					rm.FailGameplayAtlasLoad("Visual Texture2DArray is invalid after threaded load: " + VisualAtlasPath);
					return;
				}
				rm._adobeAnimateVisualTextureArray = textureLayered;
				rm._gameplayAtlasVisualReadyUsec = Time.GetTicksUsec();
				break;
			}
			case ResourceLoader.ThreadLoadStatus.InProgress:
				break;
			default:
				rm.FailGameplayAtlasLoad($"Visual Texture2DArray load failed: status={threadLoadStatus}, path={VisualAtlasPath}");
				return;
			}
		}
		if (!GodotObject.IsInstanceValid(rm._adobeAnimateGpuPoseTextureArray))
		{
			ResourceLoader.ThreadLoadStatus threadLoadStatus2 = ResourceLoader.LoadThreadedGetStatus(PoseAtlasPath);
			switch (threadLoadStatus2)
			{
			case ResourceLoader.ThreadLoadStatus.Loaded:
			{
				TextureLayered textureLayered2 = ResourceLoader.LoadThreadedGet(PoseAtlasPath) as TextureLayered;
				if (!GodotObject.IsInstanceValid(textureLayered2) || !textureLayered2.GetRid().IsValid)
				{
					rm.FailGameplayAtlasLoad("Pose Texture2DArray is invalid after threaded load: " + PoseAtlasPath);
					return;
				}
				rm._adobeAnimateGpuPoseTextureArray = textureLayered2;
				break;
			}
			case ResourceLoader.ThreadLoadStatus.InProgress:
				break;
			default:
				rm.FailGameplayAtlasLoad($"Pose Texture2DArray load failed: status={threadLoadStatus2}, path={PoseAtlasPath}");
				return;
			}
		}
		if (GodotObject.IsInstanceValid(rm._adobeAnimateVisualTextureArray) && GodotObject.IsInstanceValid(rm._adobeAnimateGpuPoseTextureArray))
		{
			TextureLayered textureLayered3 = AdobeAnimateGlobalAtlasCache.PreloadVisualTextureArray();
			TextureLayered textureLayered4 = AdobeAnimateGlobalAtlasCache.PreloadGpuPoseTextureArray();
			if (!GodotObject.IsInstanceValid(textureLayered3) || !GodotObject.IsInstanceValid(textureLayered4) || textureLayered3.GetRid() != rm._adobeAnimateVisualTextureArray.GetRid() || textureLayered4.GetRid() != rm._adobeAnimateGpuPoseTextureArray.GetRid())
			{
				rm.FailGameplayAtlasLoad("Gameplay atlas cache did not retain the same Visual/Pose TextureArray RIDs loaded by ResourceManager.");
				return;
			}
			rm._adobeAnimateVisualTextureArray = textureLayered3;
			rm._adobeAnimateGpuPoseTextureArray = textureLayered4;
			rm._gameplayAtlasPoseReadyUsec = Time.GetTicksUsec();
			rm._gameplayAtlasLoadState = ResourceManager.GameplayAtlasLoadState.Ready;
			rm._gameplayAtlasLoadError = string.Empty;
		}
		else if (GodotObject.IsInstanceValid(rm._adobeAnimateVisualTextureArray))
		{
			rm._gameplayAtlasLoadState = ResourceManager.GameplayAtlasLoadState.LoadingPose;
		}
	}

	private sealed class FastLoadRunner
	{
		private readonly ResourceManager _rm;
		private readonly TaskCompletionSource<bool> _tcs = new TaskCompletionSource<bool>();
		private SceneTree _tree;
		private int _phase;

		private ulong _totalBeginUsec;
		private ResourceManager.FullGameplayCoreSnapshot _coreSnapshot;
		private FullGameplayResourceManifestData _manifest;
		private System.Collections.Generic.Dictionary<string, TowerDefensePacketBankData> _packetBanks;
		private System.Collections.Generic.Dictionary<string, Resource> _uniqueCharRoots;
		private System.Collections.Generic.Dictionary<string, Resource> _uniqueSpriteRoots;
		private System.Collections.Generic.Dictionary<string, Resource> _uniquePacketRoots;
		private List<PathBatch> _coreBatches;
		private List<PathBatch> _rootBatches;
		private int _coreIdx;
		private int _rootIdx;
		private int _totalBatches;
		private int _completed;
		private ulong _lastEmitUsec;
		private ulong _charStartUsec;
		private ulong _charEndUsec;
		private ulong _spriteStartUsec;
		private ulong _packetStartUsec;
		private ulong _packetEndUsec;
		private long _coreStartTs;

		private System.Collections.Generic.Dictionary<string, Resource> _characterScenes;
		private System.Collections.Generic.Dictionary<string, Resource> _sprites;
		private System.Collections.Generic.Dictionary<string, Resource> _packets;

		public Task Task => _tcs.Task;

		public FastLoadRunner(ResourceManager rm)
		{
			_rm = rm;
		}

		private static List<PathBatch> BuildBatches(List<LoadTarget> targets)
		{
			List<PathBatch> list = new List<PathBatch>(targets.Count);
			System.Collections.Generic.Dictionary<string, PathBatch> byPath = new System.Collections.Generic.Dictionary<string, PathBatch>(StringComparer.Ordinal);
			foreach (LoadTarget item in targets)
			{
				if (!byPath.TryGetValue(item.ResolvedPath, out var batch))
				{
					batch = new PathBatch { ResolvedPath = item.ResolvedPath };
					byPath[item.ResolvedPath] = batch;
					list.Add(batch);
				}
				batch.Targets.Add(item);
			}
			return list;
		}

		public void Start()
		{
			InitRuntime(suppressVsync: true);
			try
			{
				BeginGameplayAtlasPreloadFast(_rm);
				_totalBeginUsec = Time.GetTicksUsec();
				StartupLoadDiagnostics.Mark("core.config.begin");
				ResourceManager.WarmConfigResourcesOnMainThread();
				StartupLoadDiagnostics.Mark("core.config.end");
				StartupLoadDiagnostics.Mark("core.registries.begin");
				ResourceManager.InitializeRegistriesOnMainThread();
				StartupLoadDiagnostics.Mark("core.registries.end");

				_coreSnapshot = new ResourceManager.FullGameplayCoreSnapshot();
				_rm.currentStep = 1;
				_rm.IndexBgmPaths(_coreSnapshot.BgmPaths);
				_coreSnapshot.RegistryRoots = FullGameplayResourceManifest.GetRegistryRoots(ResourceManager.CHARACTER_RESOURCE);
				_manifest = FullGameplayResourceManifest.ReadAndValidate(ResourceManager.FULL_GAMEPLAY_RESOURCE_MANIFEST, ResourceManager.CHARACTER_RESOURCE, ResourceManager.PACKET_BANK_RESOURCE);
				List<string> missing = FullGameplayResourceManifest.ValidatePacketBankClosure(ResourceManager.PACKET_BANK_RESOURCE, _coreSnapshot.RegistryRoots);
				_rm._packetBankMissingCount = missing.Count;
				if (missing.Count > 0)
				{
					throw new InvalidOperationException("PacketBank closure validation failed: " + string.Join(" | ", missing));
				}

				_packetBanks = ResourceManager.BuildExpandedPacketBanks();
				_uniqueCharRoots = new System.Collections.Generic.Dictionary<string, Resource>(StringComparer.OrdinalIgnoreCase);
				_uniqueSpriteRoots = new System.Collections.Generic.Dictionary<string, Resource>(StringComparer.OrdinalIgnoreCase);
				_uniquePacketRoots = new System.Collections.Generic.Dictionary<string, Resource>(StringComparer.OrdinalIgnoreCase);

				List<LoadTarget> coreTargets = new List<LoadTarget>(700);
				AddDictTargets(coreTargets, ResourceManager.MAP_RESOURCE, _coreSnapshot.Maps, "CoreMap", "LOAD_MAP", 0);
				AddDictTargets(coreTargets, ResourceManager.PROJECTILE_RESOURCE, _coreSnapshot.ProjectileConfigs, "CoreProjectile", "LOAD_PROJECTILE", 2);
				AddDictTargets(coreTargets, ResourceManager.AUDIO_RESOURCE, _coreSnapshot.Audios, "CoreAudio", "LOAD_AUDIO", 4);
				AddDictTargets(coreTargets, ResourceManager.TALK_RESOURCE, _coreSnapshot.Talks, "CoreTalk", "LOAD_TALK", 6);
				AddDictTargets(coreTargets, ResourceManager.TUTORIAL_RESOURCE, _coreSnapshot.Tutorials, "CoreTutorial", "LOAD_TUTORIAL", 7);
				AddDictTargets(coreTargets, ResourceManager.COLLECTABLE_RESOURCE, _coreSnapshot.Collectables, "CoreCollectable", "LOAD_COLLECTABLE", 9);
				AddDictTargets(coreTargets, ResourceManager.SHOVEL_RESOURCE, _coreSnapshot.Shovels, "CoreShovel", "LOAD_SHOVEL", 10);
				AddDictTargets(coreTargets, ResourceManager.MOWER_RESOURCE, _coreSnapshot.Mowers, "CoreMower", "LOAD_MOWER", 11);
				AddDictTargets(coreTargets, ResourceManager.SHOP_RESOURCE, _coreSnapshot.Shops, "CoreShop", "LOAD_SHOP", 12);
				AddDictTargets(coreTargets, ResourceManager.SURVIVAL_RESOURCE, _coreSnapshot.Survivals, "CoreSurvival", "LOAD_LEVEL", 13);

				List<LoadTarget> rootTargets = new List<LoadTarget>(1700);
				foreach (string characterSceneRoot in _manifest.CharacterSceneRoots)
				{
					AddPathTarget(rootTargets, _uniqueCharRoots, characterSceneRoot, "CharacterScene", "LOAD_CHARACTER_SCENE_ROOTS", 14, expectScene: true);
				}
				foreach (string independentSpriteRoot in _manifest.IndependentSpriteRoots)
				{
					AddPathTarget(rootTargets, _uniqueSpriteRoots, independentSpriteRoot, "IndependentSprite", "LOAD_CHARACTER_SPRITE_ROOTS", 15, expectScene: true);
				}
				foreach (string packetRoot in _manifest.PacketRoots)
				{
					AddPathTarget(rootTargets, _uniquePacketRoots, packetRoot, "Packet", "LOAD_PACKET_ROOTS", 16, expectScene: false);
				}

				_coreBatches = BuildBatches(coreTargets);
				_rootBatches = BuildBatches(rootTargets);
				_totalBatches = _coreBatches.Count + _rootBatches.Count;

				_rm._gameplayResourceLoadState = GameplayResourceLoadState.LoadingGameplay;
				new TowerDefensePacketConfig();
				new TowerDefensePlantConfig();
				new TowerDefenseZombieConfig();
				new AdobeAnimateData();
				new CharacterComponentSet();

				_coreStartTs = Stopwatch.GetTimestamp();

				if (!_rm.IsInsideTree())
				{
					throw new InvalidOperationException("SceneTree became unavailable while starting gameplay resource load.");
				}
				_tree = _rm.GetTree();
				if (_tree == null)
				{
					throw new InvalidOperationException("SceneTree is null while starting gameplay resource load.");
				}
				if (StepInternal())
				{
					return;
				}
				_tree.ProcessFrame += OnProcessFrame;
			}
			catch (Exception ex)
			{
				Fail(ex);
			}
		}

		public void OnProcessFrame()
		{
			if (_phase == 3)
			{
				Detach();
				return;
			}
			try
			{
				if (!GodotObject.IsInstanceValid(_rm) || !_rm.IsInsideTree())
				{
					throw new InvalidOperationException("SceneTree became unavailable while loading gameplay resources.");
				}
				StepInternal();
			}
			catch (Exception ex)
			{
				Fail(ex);
			}
		}

		private void LoadBatchDirect(PathBatch batch)
		{
			LoadTarget rep = batch.Targets[0];
			if (rep.Category == "CharacterScene" && _charStartUsec == 0L)
			{
				_charStartUsec = Time.GetTicksUsec();
			}
			else if (rep.Category == "IndependentSprite" && _spriteStartUsec == 0L)
			{
				_spriteStartUsec = Time.GetTicksUsec();
			}
			else if (rep.Category == "Packet" && _packetStartUsec == 0L)
			{
				_packetStartUsec = Time.GetTicksUsec();
			}

			long startTs = Stopwatch.GetTimestamp();
			Resource resource = null;
			if (ResourceLoader.HasCached(batch.ResolvedPath))
			{
				resource = ResourceLoader.GetCachedRef(batch.ResolvedPath);
			}
			if (!GodotObject.IsInstanceValid(resource))
			{
				resource = GD.Load(batch.ResolvedPath);
			}
			if (!GodotObject.IsInstanceValid(resource))
			{
				throw new InvalidOperationException($"Built-in gameplay resource failed to load: category={rep.Category}, key={rep.Key}, path={batch.ResolvedPath}");
			}

			double totalMilliseconds = Stopwatch.GetElapsedTime(startTs).TotalMilliseconds;
			ulong pubStart = Time.GetTicksUsec();
			foreach (LoadTarget target in batch.Targets)
			{
				if (target.ExpectPackedScene && !(resource is PackedScene))
				{
					throw new InvalidOperationException($"Full gameplay root has the wrong type: category={target.Category}, path={target.RawPath}, actual={resource.GetType().FullName}, expected=PackedScene");
				}
				target.TargetDict[target.Key] = resource;
			}
			double publishMilliseconds = (double)(Time.GetTicksUsec() - pubStart) / 1000.0;
			foreach (LoadTarget target2 in batch.Targets)
			{
				string path = (target2.Category.StartsWith("Core", StringComparison.Ordinal) ? resource.ResourcePath : target2.RawPath);
				_rm._rootLoadMetrics.Add(new FullGameplayRootLoadMetric(target2.Category, path, totalMilliseconds, publishMilliseconds));
			}

			if (rep.Category == "CharacterScene")
			{
				_charEndUsec = Time.GetTicksUsec();
			}
			else if (rep.Category == "Packet")
			{
				_packetEndUsec = Time.GetTicksUsec();
			}

			_completed++;
			ulong nowEmit = Time.GetTicksUsec();
			if (_completed == 1 || _completed == _totalBatches || nowEmit - _lastEmitUsec >= ProgressThrottleUsec)
			{
				_lastEmitUsec = nowEmit;
				_rm.currentStep = rep.StepId;
				_rm.stepName = rep.StepName;
				_rm.EmitLoadResourceProgress(rep.StepId, rep.StepName, rep.Key, _completed, _totalBatches);
			}
		}

		private bool StepInternal()
		{
			const ulong AndroidFrameBudgetUsec = 25000uL;
			ulong frameStart = Time.GetTicksUsec();

			if (_phase == 0)
			{
				while (_coreIdx < _coreBatches.Count)
				{
					LoadBatchDirect(_coreBatches[_coreIdx++]);
					PumpGameplayAtlasPreloadFast(_rm);
					if (Time.GetTicksUsec() - frameStart >= AndroidFrameBudgetUsec)
					{
						return false;
					}
				}
				_phase = 1;
			}

			if (_phase == 1)
			{
				PumpGameplayAtlasPreloadFast(_rm);
				if (_rm._gameplayAtlasLoadState == ResourceManager.GameplayAtlasLoadState.LoadingVisual || _rm._gameplayAtlasLoadState == ResourceManager.GameplayAtlasLoadState.LoadingPose)
				{
					return false;
				}
				if (!_rm.AreGameplayAtlasesReady)
				{
					throw new InvalidOperationException($"Gameplay atlases are not ready: {_rm._gameplayAtlasLoadState}, {_rm._gameplayAtlasLoadError}");
				}
				_phase = 2;
				frameStart = Time.GetTicksUsec();
			}

			if (_phase == 2)
			{
				while (_rootIdx < _rootBatches.Count)
				{
					LoadBatchDirect(_rootBatches[_rootIdx++]);
					if (Time.GetTicksUsec() - frameStart >= AndroidFrameBudgetUsec)
					{
						return false;
					}
				}

				_rm.currentStep = 13;
				_rm.stepName = "LOAD_LEVEL";
				_rm.LoadLevelData(_coreSnapshot.Levels);
				ulong doneUsec = Time.GetTicksUsec();
				_rm._coreMilliseconds = Math.Max((double)(doneUsec - _totalBeginUsec) / 1000.0, Stopwatch.GetElapsedTime(_coreStartTs).TotalMilliseconds);
				_rm._characterSceneMilliseconds = ((_charEndUsec > _charStartUsec) ? ((double)(_charEndUsec - _charStartUsec) / 1000.0) : 0.0);
				_characterScenes = ResourceManager.BindPackedSceneNames(new System.Collections.Generic.Dictionary<string, string>(_coreSnapshot.RegistryRoots.ScenePathByCharacter, StringComparer.OrdinalIgnoreCase), _uniqueCharRoots, "CharacterScene");
				ulong spStart = ((_spriteStartUsec != 0) ? _spriteStartUsec : Time.GetTicksUsec());
				_sprites = _rm.BindSpriteNamesFromCache(new System.Collections.Generic.Dictionary<string, string>(_coreSnapshot.RegistryRoots.SpritePathByCharacter, StringComparer.OrdinalIgnoreCase), _uniqueSpriteRoots);
				_rm._spriteMilliseconds = Math.Max(0.01, (double)(Time.GetTicksUsec() - spStart) / 1000.0);
				_packets = ResourceManager.BindResourceNames(new System.Collections.Generic.Dictionary<string, string>(_coreSnapshot.RegistryRoots.PacketPathByName, StringComparer.OrdinalIgnoreCase), _uniquePacketRoots, "Packet");
				_rm._packetMilliseconds = ((_packetEndUsec > _packetStartUsec) ? ((double)(_packetEndUsec - _packetStartUsec) / 1000.0) : 0.0);
				_rm.currentStep = 17;
				_rm.stepName = "VALIDATE_FULL_GAMEPLAY_RESOURCES";
				_rm.EmitLoadPercentageForCurrentStep(_rm.stepName);
				ResourceManager.ValidateCompletePublication(_coreSnapshot.RegistryRoots, _manifest, _characterScenes, _sprites, _packets, _packetBanks);

				Detach();
				RestoreVsync();
				ResourceManager.FullGameplayRootSnapshot rootSnapshot = new ResourceManager.FullGameplayRootSnapshot(_characterScenes, _sprites, _packets, _packetBanks);
				_phase = 3;
				_rm.PublishReady(_coreSnapshot, rootSnapshot);
				_tcs.TrySetResult(true);
				return true;
			}

			return true;
		}

		private void Detach()
		{
			if (_tree != null)
			{
				try
				{
					_tree.ProcessFrame -= OnProcessFrame;
				}
				catch
				{
				}
				_tree = null;
			}
		}

		private void Fail(Exception ex)
		{
			Detach();
			RestoreVsync();
			_phase = 3;
			try
			{
				_rm?.FailFullGameplayLoad(ex);
			}
			finally
			{
				_tcs.TrySetResult(false);
			}
		}
	}

	public static Task LoadFullGameplayResourcesFastAsync(ResourceManager rm)
	{
		FastLoadRunner runner = new FastLoadRunner(rm);
		runner.Start();
		return runner.Task;
	}

	private static void AddDictTargets(List<LoadTarget> list, Json registry, System.Collections.Generic.Dictionary<string, Resource> dest, string category, string stepName, int stepId)
	{
		dest.Clear();
		Godot.Collections.Dictionary dictionary = ResourceManager.RequireJsonDictionary(registry, stepName);
		foreach (Variant key2 in dictionary.Keys)
		{
			string key = key2.AsString();
			string text = dictionary[key2].AsString();
			string resolvedPath = ResolveAndCheckPath(text, category, key);
			list.Add(new LoadTarget
			{
				Category = category,
				StepName = stepName,
				StepId = stepId,
				RawPath = text,
				ResolvedPath = resolvedPath,
				Key = key,
				ExpectPackedScene = false,
				TargetDict = dest
			});
		}
	}

	private static void AddPathTarget(List<LoadTarget> list, System.Collections.Generic.Dictionary<string, Resource> dest, string raw, string category, string stepName, int stepId, bool expectScene)
	{
		string resolvedPath = ResolveAndCheckPath(raw, category, raw);
		list.Add(new LoadTarget
		{
			Category = category,
			StepName = stepName,
			StepId = stepId,
			RawPath = raw,
			ResolvedPath = resolvedPath,
			Key = raw,
			ExpectPackedScene = expectScene,
			TargetDict = dest
		});
	}

	private static string ResolveAndCheckPath(string configuredPath, string category, string key)
	{
		string text = ProjectResourceUidCache.ResolveResourcePath(configuredPath).Replace('\\', '/');
		if (string.IsNullOrWhiteSpace(text) || !ResourceLoader.Exists(text))
		{
			throw new InvalidOperationException($"Built-in gameplay resource path is missing: category={category}, key={key}, path={configuredPath}, resolved={text}");
		}
		return text;
	}

	public static void ProcessLoadingViewFast(LoadingDefaultView view, double delta)
	{
		if (view._currentValue < view._percentage)
		{
			float num = (float)delta;
			float num2 = ((view._percentage >= 0.999f) ? MathF.Min(num * 4.5f, 0.25f) : MathF.Min(num, 1f / 30f));
			float num3 = Mathf.Lerp(view._currentValue, view._percentage, Mathf.Min((view._currentValue * 2f + 0.5f) * num2, 1f));
			if (view._percentage >= 0.999f && num3 > 0.96f)
			{
				num3 = 1f;
			}
			view._currentValue = num3;
			view._progressBar.Value = view._currentValue;
			view.UpdateLoadingAnimationPlayback(view._currentValue);
			if (view.CanAnimateSodRollCap())
			{
				view._sodRollCap.Position = new Vector2(view._currentValue * 315f, -26f + view._currentValue * 30f);
				view._sodRollCap.Rotation = (float)Math.PI * 4f * view._currentValue;
				view._sodRollCap.Scale = Vector2.One * (1f - view._currentValue * 0.75f);
			}
		}
		if (view._currentValue >= 0.95f && GodotObject.IsInstanceValid(view._sodRollCap))
		{
			view._sodRollCap.Visible = false;
		}
	}
}
