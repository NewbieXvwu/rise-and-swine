using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Audio
{
	public class CommonAudio : ScriptableObject
	{
		public GameObject MusicTheme
		{
			get
			{
				return m_bundleMusicTheme.LoadValue<GameObject>();
			}
		}

		public GameObject LevelSelectionMusic
		{
			get
			{
				return m_bundleLevelSelectionMusic.LoadValue<GameObject>();
			}
		}

		public GameObject InFlightMusic
		{
			get
			{
				return m_bundleInFlightMusic.LoadValue<GameObject>();
			}
		}

		public GameObject BuildMusic
		{
			get
			{
				return m_bundleBuildMusic.LoadValue<GameObject>();
			}
		}

		public GameObject FeedingMusic
		{
			get
			{
				return m_bundleFeedingMusic.LoadValue<GameObject>();
			}
		}

		public GameObject AmbientJungle
		{
			get
			{
				return m_bundleAmbientJungle.LoadValue<GameObject>();
			}
		}

		public GameObject AmbientPlateau
		{
			get
			{
				return m_bundleAmbientPlateau.LoadValue<GameObject>();
			}
		}

		public GameObject AmbientCave
		{
			get
			{
				return m_bundleAmbientCave.LoadValue<GameObject>();
			}
		}

		public GameObject AmbientNight
		{
			get
			{
				return m_bundleAmbientNight.LoadValue<GameObject>();
			}
		}

		public GameObject AmbientMorning
		{
			get
			{
				return m_bundleAmbientMorning.LoadValue<GameObject>();
			}
		}

		public GameObject AmbientHalloween
		{
			get
			{
				return m_bundleAmbientHalloween.LoadValue<GameObject>();
			}
		}

		public GameObject AmbientMaya
		{
			get
			{
				return m_bundleAmbientMaya.LoadValue<GameObject>();
			}
		}

		public GameObject CakeRaceTheme
		{
			get
			{
				return m_bundleCakeRaceTheme.LoadValue<GameObject>();
			}
		}

		public GameObject XmasThemeSong
		{
			get
			{
				return m_bundleXmasThemeSong.LoadValue<GameObject>();
			}
		}

		public void Initialize()
		{
			menuClick = GetAudioSource(m_bundleMenuClick);
			gadgetButtonClick = GetAudioSource(m_bundleGadgetButtonClick);
			menuHover = GetAudioSource(m_bundleMenuHover);
			goalBoxCollected = GetAudioSource(m_bundleGoalBoxCollected);
			bonusBoxCollected = GetAudioSource(m_bundleBonusBoxCollected);
			dessertCollected = GetAudioSource(m_bundleDessertCollected);
			placePart = GetAudioSource(m_bundlePlacePart);
			rotatePart = GetAudioSource(m_bundleRotatePart);
			dragPart = GetAudioSource(m_bundleDragPart);
			removePart = GetAudioSource(m_bundleRemovePart);
			clearBuildGrid = GetAudioSource(m_bundleClearBuildGrid);
			buildContraption = GetAudioSource(m_bundleBuildContraption);
			victory = GetAudioSource(m_bundleVictory);
			starEffects = GetAudioSources(m_bundleStarEffects);
			starLoops = GetAudioSources(m_bundleStarLoops);
			balloonPop = GetAudioSource(m_bundleBalloonPop);
			fan = GetAudioSource(m_bundleFan);
			propeller = GetAudioSource(m_bundlePropeller);
			motorWheelLoop = GetAudioSource(m_bundleMotorWheelLoop);
			normalWheelLoop = GetAudioSource(m_bundleNormalWheelLoop);
			smallWheelLoop = GetAudioSource(m_bundleSmallWheelLoop);
			woodenWheelLoop = GetAudioSource(m_bundleWoodenWheelLoop);
			stickyWheelLoop = GetAudioSource(m_bundleStickyWheelLoop);
			rotorLoop = GetAudioSource(m_bundleRotorLoop);
			bellowsPuff = GetAudioSource(m_bundleBellowsPuff);
			electricEngine = GetAudioSource(m_bundleElectricEngine);
			engine = GetAudioSource(m_bundleEngine);
			V8Engine = GetAudioSource(m_bundleV8Engine);
			bottleCork = GetAudioSource(m_bundleBottleCork);
			umbrellaOpen = GetAudioSource(m_bundleUmbrellaOpen);
			umbrellaClose = GetAudioSource(m_bundleUmbrellaClose);
			tntExplosion = GetAudioSource(m_bundleTntExplosion);
			sandbagCollision = GetAudioSource(m_bundleSandbagCollision);
			springBoxingGloveShoot = GetAudioSource(m_bundleSpringBoxingGloveShoot);
			springBoxingGloveWinding = GetAudioSource(m_bundleSpringBoxingGloveWinding);
			grapplingHookAttach = GetAudioSource(m_bundleGrapplingHookAttach);
			grapplingHookDetach = GetAudioSource(m_bundleGrapplingHookDetach);
			grapplingHookLaunch = GetAudioSource(m_bundleGrapplingHookLaunch);
			grapplingHookMiss = GetAudioSource(m_bundleGrapplingHookMiss);
			grapplingHookReeling = GetAudioSource(m_bundleGrapplingHookReeling);
			grapplingHookReset = GetAudioSource(m_bundleGrapplingHookReset);
			kickerDetach = GetAudioSource(m_bundleKickerDetach);
			SuperGlueApplied = GetAudioSource(m_bundleSuperGlueApplied);
			SuperMagnetApplied = GetAudioSource(m_bundleSuperMagnetApplied);
			TurboChargeApplied = GetAudioSource(m_bundleTurboChargeApplied);
			collisionMetalHit = GetAudioSources(m_bundleCollisionMetalHit);
			collisionMetalDamage = GetAudioSources(m_bundleCollisionMetalDamage);
			collisionMetalBreak = GetAudioSources(m_bundleCollisionMetalBreak);
			collisionWoodHit = GetAudioSources(m_bundleCollisionWoodHit);
			collisionWoodDamage = GetAudioSources(m_bundleCollisionWoodDamage);
			collisionWoodDestroy = GetAudioSources(m_bundleCollisionWoodDestroy);
			tutorialIn = GetAudioSource(m_bundleTutorialIn);
			tutorialOut = GetAudioSource(m_bundleTutorialOut);
			tutorialFlip = GetAudioSource(m_bundleTutorialFlip);
			cameraZoomIn = GetAudioSource(m_bundleCameraZoomIn);
			cameraZoomOut = GetAudioSource(m_bundleCameraZoomOut);
			jokerLevelUnlocked = GetAudioSource(m_bundleJokerLevelUnlocked);
			sandboxLevelUnlocked = GetAudioSource(m_bundleSandboxLevelUnlocked);
			birdWakeUp = GetAudioSource(m_bundleBirdWakeUp);
			birdShot = GetAudioSource(m_bundleBirdShot);
			slingshotStretched = GetAudioSource(m_bundleSlingshotStretched);
			partSlideOnIceLoop = GetAudioSources(m_bundlePartSlideOnIceLoop);
			motorWheelOnIceStart = GetAudioSource(m_bundleMotorWheelOnIceStart);
			motorWheelOnIceLoop = GetAudioSource(m_bundleMotorWheelOnIceLoop);
			gearboxSwitch = GetAudioSource(m_bundleGearboxSwitch);
			environmentFanStart = GetAudioSource(m_bundleEnvironmentFanStart);
			environmentFanLoop = GetAudioSource(m_bundleEnvironmentFanLoop);
			toggleNightVision = GetAudioSource(m_bundleToggleNightVision);
			toggleLamp = GetAudioSource(m_bundleToggleLamp);
			ancientPigDisappear = GetAudioSource(m_bundleAncientPigDisappear);
			goldenPigHit = GetAudioSources(m_bundleGoldenPigHit);
			goldenPigRoll = GetAudioSource(m_bundleGoldenPigRoll);
			secretStatueFound = GetAudioSource(m_bundleSecretStatueFound);
			pigFall = GetAudioSource(m_bundlePigFall);
			bridgeBreak = GetAudioSource(m_bundleBridgeBreak);
			pressureButtonClick = GetAudioSource(m_bundlePressureButtonClick);
			pressureButtonRelease = GetAudioSource(m_bundlePressureButtonRelease);
			collisionRockBreak = GetAudioSources(m_bundleCollisionRockBreak);
			snoutCoinHit = GetAudioSources(m_bundleSnoutCoinHit);
			snoutCoinFly = GetAudioSources(m_bundleSnoutCoinFly);
			snoutCoinPurchase = GetAudioSource(m_bundleSnoutCoinPurchase);
			snoutCoinIntro = GetAudioSource(m_bundleSnoutCoinIntro);
			snoutCoinUse = GetAudioSource(m_bundleSnoutCoinUse);
			snoutCoinUnlock = GetAudioSource(m_bundleSnoutCoinUnlock);
			inactiveButton = GetAudioSource(m_bundleInactiveButton);
			toggleEpisode = GetAudioSource(m_bundleToggleEpisode);
			snoutCoinCounterLoop = GetAudioSource(m_bundleSnoutCoinCounterLoop);
			craftAmbience = GetAudioSource(m_bundleCraftAmbience);
			craftEmpty = GetAudioSource(m_bundleCraftEmpty);
			craftLeverCrank = GetAudioSource(m_bundleCraftLeverCrank);
			machineIdles = GetAudioSources(m_bundleMachineIdles);
			machineIntro = GetAudioSource(m_bundleMachineIntro);
			craftPart = GetAudioSource(m_bundleCraftPart);
			ejectScrap = GetAudioSource(m_bundleEjectScrap);
			ejectScrapButton = GetAudioSource(m_bundleEjectScrapButton);
			insertScrap = GetAudioSource(m_bundleInsertScrap);
			lightBulb = GetAudioSource(m_bundleLightBulb);
			pullChain = GetAudioSource(m_bundlePullChain);
			releaseChain = GetAudioSource(m_bundleReleaseChain);
			goldenCrateHits = GetAudioSources(m_bundleGoldenCrateHits);
			metalCrateHits = GetAudioSources(m_bundleMetalCrateHits);
			woodenCrateHits = GetAudioSources(m_bundleWoodenCrateHits);
			salvagePart = GetAudioSource(m_bundleSalvagePart);
			bellowsFarts = GetAudioSources(m_bundleBellowsFarts);
			alienEngineLoop = GetAudioSource(m_bundleAlienEngineLoop);
			giftTNTExplosion = GetAudioSource(m_bundleGiftTNTExplosion);
			cratePillowHit = GetAudioSources(m_bundleCratePillowHit);
			pillowDrops = GetAudioSources(m_bundlePillowDrops);
			nutFly = GetAudioSources(m_bundleNutFly);
			nutHit = GetAudioSources(m_bundleNutHit);
			lootcrateEpicWow = GetAudioSource(m_bundleLootcrateEpicWow);
			partCraftedJingle = GetAudioSource(m_bundlePartCraftedJingle);
			rewardBounce = GetAudioSources(m_bundleRewardBounce);
			lootWheelTickSounds = GetAudioSources(m_bundleLootWheelTickSounds);
			lootWheelJackPot = GetAudioSource(m_bundleLootWheelJackPot);
			lootWheelPrizeFly = GetAudioSource(m_bundleLootWheelPrizeFly);
			lootWheelStarExplosion = GetAudioSource(m_bundleLootWheelStarExplosion);
			confetti = GetAudioSource(m_bundleConfetti);
			refereePigFall = GetAudioSource(m_bundleRefereePigFall);
			refereePigFallImpact = GetAudioSource(m_bundleRefereePigFallImpact);
			refereePigFlag = GetAudioSource(m_bundleRefereePigFlag);
			refereePigImpact = GetAudioSource(m_bundleRefereePigImpact);
			refereePigWhistle = GetAudioSource(m_bundleRefereePigWhistle);
			safeDrop = GetAudioSource(m_bundleSafeDrop);
			scoreCountDown = GetAudioSources(m_bundleScoreCountDown);
			scoreCountUp = GetAudioSources(m_bundleScoreCountUp);
			winTrumpet = GetAudioSources(m_bundleWinTrumpet);
			youWinPillowAppear = GetAudioSource(m_bundleYouWinPillowAppear);
			xpGain = GetAudioSources(m_bundleXPGain);
			ghostBalloonPop = GetAudioSources(m_bundleGhostBalloonPop);
			ghostBalloonWail = GetAudioSources(m_bundleGhostBalloonWail);
			marbleCrateHits = GetAudioSources(m_bundleMarbleCrateHits);
			glassCrateHits = GetAudioSources(m_bundleGlassCrateHits);
			timeBombAlarm = GetAudioSources(m_bundleTimeBombAlarm);
			alienLaserFire = GetAudioSources(m_bundleAlienLaserFire);
			alienFan = GetAudioSource(m_bundleAlienFan);
			alienRotor = GetAudioSource(m_bundleAlienRotor);
			jingleBell = GetAudioSource(m_bundleJingleBell);
			alienSodaBottleStart = GetAudioSource(m_bundleAlienSodaBottleStart);
			alienSodaBottleLoop = GetAudioSource(m_bundleAlienSodaBottleLoop);
			alienBeepBoop = GetAudioSource(m_bundleAlienBeepBoop);
			alienLanguage = GetAudioSources(m_bundleAlienLanguage);
			alienMachineReveal = GetAudioSource(m_bundleAlienMachineReveal);
			craftingSlime = GetAudioSource(m_bundleCraftingSlime);
			alienBellows = GetAudioSources(m_bundleAlienBellows);
			alienPunch = GetAudioSource(m_bundleAlienPunch);
			scoreAnticipation = GetAudioSources(m_bundleScoreAnticipation);
			scoreImpact = GetAudioSource(m_bundleScoreImpact);
			Bundle.UnloadAssetBundle(m_bundleEnvironmentFanLoop.AssetBundle, false);
		}

		private AudioSource GetAudioSource(BundleDataObject bundleDataObject)
		{
			GameObject prefab = bundleDataObject.LoadValue<GameObject>();
			if (prefab != null)
			{
				AudioSource source = prefab.GetComponent<AudioSource>();
				AddLoadedBundle(bundleDataObject, source);
				return source;
			}
			return null;
		}

		private AudioSource[] GetAudioSources(BundleDataObject[] bundleDataObject)
		{
			List<AudioSource> sources = new List<AudioSource>();
			for (int i = 0; i < bundleDataObject.Length; i++)
			{
				AudioSource audioSource = GetAudioSource(bundleDataObject[i]);
				if (audioSource != null)
				{
					AddLoadedBundle(bundleDataObject[i], audioSource);
					sources.Add(audioSource);
				}
			}
			return sources.ToArray();
		}

		private void AddLoadedBundle(BundleDataObject bundleDataObject, AudioSource source)
		{
			if (loadedSources == null)
			{
				loadedSources = new Dictionary<string, AudioSource>();
			}
			if (!loadedSources.ContainsKey(bundleDataObject.AssetName))
			{
				loadedSources.Add(bundleDataObject.AssetName, source);
			}
		}

		public AudioSource GetLoadedAudioSource(BundleDataObject bundleDataObject)
		{
			if (loadedSources == null || !loadedSources.ContainsKey(bundleDataObject.AssetName))
			{
				return null;
			}
			return loadedSources[bundleDataObject.AssetName];
		}

		[FormerlySerializedAs("bundleMusicTheme")]
		[SerializeField]
		private BundleDataObject m_bundleMusicTheme;

		[FormerlySerializedAs("bundleLevelSelectionMusic")]
		[SerializeField]
		private BundleDataObject m_bundleLevelSelectionMusic;

		[FormerlySerializedAs("bundleInFlightMusic")]
		[SerializeField]
		private BundleDataObject m_bundleInFlightMusic;

		[FormerlySerializedAs("bundleBuildMusic")]
		[SerializeField]
		private BundleDataObject m_bundleBuildMusic;

		[FormerlySerializedAs("bundleFeedingMusic")]
		[SerializeField]
		private BundleDataObject m_bundleFeedingMusic;

		[FormerlySerializedAs("bundleAmbientJungle")]
		[SerializeField]
		private BundleDataObject m_bundleAmbientJungle;

		[FormerlySerializedAs("bundleAmbientPlateau")]
		[SerializeField]
		private BundleDataObject m_bundleAmbientPlateau;

		[FormerlySerializedAs("bundleAmbientCave")]
		[SerializeField]
		private BundleDataObject m_bundleAmbientCave;

		[FormerlySerializedAs("bundleAmbientNight")]
		[SerializeField]
		private BundleDataObject m_bundleAmbientNight;

		[FormerlySerializedAs("bundleAmbientMorning")]
		[SerializeField]
		private BundleDataObject m_bundleAmbientMorning;

		[FormerlySerializedAs("bundleAmbientHalloween")]
		[SerializeField]
		private BundleDataObject m_bundleAmbientHalloween;

		[FormerlySerializedAs("bundleAmbientMaya")]
		[SerializeField]
		private BundleDataObject m_bundleAmbientMaya;

		[FormerlySerializedAs("bundleCakeRaceTheme")]
		[SerializeField]
		private BundleDataObject m_bundleCakeRaceTheme;

		[FormerlySerializedAs("bundleXmasThemeSong")]
		[SerializeField]
		private BundleDataObject m_bundleXmasThemeSong;

		[FormerlySerializedAs("bundleMenuClick")]
		[SerializeField]
		private BundleDataObject m_bundleMenuClick;

		[HideInInspector]
		public AudioSource menuClick;

		[FormerlySerializedAs("bundleGadgetButtonClick")]
		[SerializeField]
		private BundleDataObject m_bundleGadgetButtonClick;

		[HideInInspector]
		public AudioSource gadgetButtonClick;

		[FormerlySerializedAs("bundleMenuHover")]
		[SerializeField]
		private BundleDataObject m_bundleMenuHover;

		[HideInInspector]
		public AudioSource menuHover;

		[FormerlySerializedAs("bundleGoalBoxCollected")]
		[SerializeField]
		private BundleDataObject m_bundleGoalBoxCollected;

		[HideInInspector]
		public AudioSource goalBoxCollected;

		[FormerlySerializedAs("bundleBonusBoxCollected")]
		[SerializeField]
		private BundleDataObject m_bundleBonusBoxCollected;

		[HideInInspector]
		public AudioSource bonusBoxCollected;

		[FormerlySerializedAs("bundleDessertCollected")]
		[SerializeField]
		private BundleDataObject m_bundleDessertCollected;

		[HideInInspector]
		public AudioSource dessertCollected;

		[FormerlySerializedAs("bundlePlacePart")]
		[SerializeField]
		private BundleDataObject m_bundlePlacePart;

		[HideInInspector]
		public AudioSource placePart;

		[FormerlySerializedAs("bundleRotatePart")]
		[SerializeField]
		private BundleDataObject m_bundleRotatePart;

		[HideInInspector]
		public AudioSource rotatePart;

		[FormerlySerializedAs("bundleDragPart")]
		[SerializeField]
		private BundleDataObject m_bundleDragPart;

		[HideInInspector]
		public AudioSource dragPart;

		[FormerlySerializedAs("bundleRemovePart")]
		[SerializeField]
		private BundleDataObject m_bundleRemovePart;

		[HideInInspector]
		public AudioSource removePart;

		[FormerlySerializedAs("bundleClearBuildGrid")]
		[SerializeField]
		private BundleDataObject m_bundleClearBuildGrid;

		[HideInInspector]
		public AudioSource clearBuildGrid;

		[FormerlySerializedAs("bundleBuildContraption")]
		[SerializeField]
		private BundleDataObject m_bundleBuildContraption;

		[HideInInspector]
		public AudioSource buildContraption;

		[FormerlySerializedAs("bundleVictory")]
		[SerializeField]
		private BundleDataObject m_bundleVictory;

		[HideInInspector]
		public AudioSource victory;

		[FormerlySerializedAs("bundleStarEffects")]
		[SerializeField]
		private BundleDataObject[] m_bundleStarEffects;

		[HideInInspector]
		public AudioSource[] starEffects;

		[FormerlySerializedAs("bundleStarLoops")]
		[SerializeField]
		private BundleDataObject[] m_bundleStarLoops;

		[HideInInspector]
		public AudioSource[] starLoops;

		[FormerlySerializedAs("bundleBalloonPop")]
		[SerializeField]
		private BundleDataObject m_bundleBalloonPop;

		[HideInInspector]
		public AudioSource balloonPop;

		[FormerlySerializedAs("bundleFan")]
		[SerializeField]
		private BundleDataObject m_bundleFan;

		[HideInInspector]
		public AudioSource fan;

		[FormerlySerializedAs("bundlePropeller")]
		[SerializeField]
		private BundleDataObject m_bundlePropeller;

		[HideInInspector]
		public AudioSource propeller;

		[FormerlySerializedAs("bundleMotorWheelLoop")]
		[SerializeField]
		private BundleDataObject m_bundleMotorWheelLoop;

		[HideInInspector]
		public AudioSource motorWheelLoop;

		[FormerlySerializedAs("bundleNormalWheelLoop")]
		[SerializeField]
		private BundleDataObject m_bundleNormalWheelLoop;

		[HideInInspector]
		public AudioSource normalWheelLoop;

		[FormerlySerializedAs("bundleSmallWheelLoop")]
		[SerializeField]
		private BundleDataObject m_bundleSmallWheelLoop;

		[HideInInspector]
		public AudioSource smallWheelLoop;

		[FormerlySerializedAs("bundleWoodenWheelLoop")]
		[SerializeField]
		private BundleDataObject m_bundleWoodenWheelLoop;

		[HideInInspector]
		public AudioSource woodenWheelLoop;

		[FormerlySerializedAs("bundleStickyWheelLoop")]
		[SerializeField]
		private BundleDataObject m_bundleStickyWheelLoop;

		[HideInInspector]
		public AudioSource stickyWheelLoop;

		[FormerlySerializedAs("bundleRotorLoop")]
		[SerializeField]
		private BundleDataObject m_bundleRotorLoop;

		[HideInInspector]
		public AudioSource rotorLoop;

		[FormerlySerializedAs("bundleBellowsPuff")]
		[SerializeField]
		private BundleDataObject m_bundleBellowsPuff;

		[HideInInspector]
		public AudioSource bellowsPuff;

		[FormerlySerializedAs("bundleElectricEngine")]
		[SerializeField]
		private BundleDataObject m_bundleElectricEngine;

		[HideInInspector]
		public AudioSource electricEngine;

		[FormerlySerializedAs("bundleEngine")]
		[SerializeField]
		private BundleDataObject m_bundleEngine;

		[HideInInspector]
		public AudioSource engine;

		[FormerlySerializedAs("bundleV8Engine")]
		[SerializeField]
		private BundleDataObject m_bundleV8Engine;

		[HideInInspector]
		public AudioSource V8Engine;

		[FormerlySerializedAs("bundleBottleCork")]
		[SerializeField]
		private BundleDataObject m_bundleBottleCork;

		[HideInInspector]
		public AudioSource bottleCork;

		[FormerlySerializedAs("bundleUmbrellaOpen")]
		[SerializeField]
		private BundleDataObject m_bundleUmbrellaOpen;

		[HideInInspector]
		public AudioSource umbrellaOpen;

		[FormerlySerializedAs("bundleUmbrellaClose")]
		[SerializeField]
		private BundleDataObject m_bundleUmbrellaClose;

		[HideInInspector]
		public AudioSource umbrellaClose;

		[FormerlySerializedAs("bundleTntExplosion")]
		[SerializeField]
		private BundleDataObject m_bundleTntExplosion;

		[HideInInspector]
		public AudioSource tntExplosion;

		[FormerlySerializedAs("bundleSandbagCollision")]
		[SerializeField]
		private BundleDataObject m_bundleSandbagCollision;

		[HideInInspector]
		public AudioSource sandbagCollision;

		[FormerlySerializedAs("bundleSpringBoxingGloveShoot")]
		[SerializeField]
		private BundleDataObject m_bundleSpringBoxingGloveShoot;

		[HideInInspector]
		public AudioSource springBoxingGloveShoot;

		[FormerlySerializedAs("bundleSpringBoxingGloveWinding")]
		[SerializeField]
		private BundleDataObject m_bundleSpringBoxingGloveWinding;

		[HideInInspector]
		public AudioSource springBoxingGloveWinding;

		[FormerlySerializedAs("bundleGrapplingHookAttach")]
		[SerializeField]
		private BundleDataObject m_bundleGrapplingHookAttach;

		[HideInInspector]
		public AudioSource grapplingHookAttach;

		[FormerlySerializedAs("bundleGrapplingHookDetach")]
		[SerializeField]
		private BundleDataObject m_bundleGrapplingHookDetach;

		[HideInInspector]
		public AudioSource grapplingHookDetach;

		[FormerlySerializedAs("bundleGrapplingHookLaunch")]
		[SerializeField]
		private BundleDataObject m_bundleGrapplingHookLaunch;

		[HideInInspector]
		public AudioSource grapplingHookLaunch;

		[FormerlySerializedAs("bundleGrapplingHookMiss")]
		[SerializeField]
		private BundleDataObject m_bundleGrapplingHookMiss;

		[HideInInspector]
		public AudioSource grapplingHookMiss;

		[FormerlySerializedAs("bundleGrapplingHookReeling")]
		[SerializeField]
		private BundleDataObject m_bundleGrapplingHookReeling;

		[HideInInspector]
		public AudioSource grapplingHookReeling;

		[FormerlySerializedAs("bundleGrapplingHookReset")]
		[SerializeField]
		private BundleDataObject m_bundleGrapplingHookReset;

		[HideInInspector]
		public AudioSource grapplingHookReset;

		[FormerlySerializedAs("bundleKickerDetach")]
		[SerializeField]
		private BundleDataObject m_bundleKickerDetach;

		[HideInInspector]
		public AudioSource kickerDetach;

		[FormerlySerializedAs("bundleSuperGlueApplied")]
		[SerializeField]
		private BundleDataObject m_bundleSuperGlueApplied;

		[HideInInspector]
		public AudioSource SuperGlueApplied;

		[FormerlySerializedAs("bundleSuperMagnetApplied")]
		[SerializeField]
		private BundleDataObject m_bundleSuperMagnetApplied;

		[HideInInspector]
		public AudioSource SuperMagnetApplied;

		[FormerlySerializedAs("bundleTurboChargeApplied")]
		[SerializeField]
		private BundleDataObject m_bundleTurboChargeApplied;

		[HideInInspector]
		public AudioSource TurboChargeApplied;

		[FormerlySerializedAs("bundleCollisionMetalHit")]
		[SerializeField]
		private BundleDataObject[] m_bundleCollisionMetalHit;

		[HideInInspector]
		public AudioSource[] collisionMetalHit;

		[FormerlySerializedAs("bundleCollisionMetalDamage")]
		[SerializeField]
		private BundleDataObject[] m_bundleCollisionMetalDamage;

		[HideInInspector]
		public AudioSource[] collisionMetalDamage;

		[FormerlySerializedAs("bundleCollisionMetalBreak")]
		[SerializeField]
		private BundleDataObject[] m_bundleCollisionMetalBreak;

		[HideInInspector]
		public AudioSource[] collisionMetalBreak;

		[FormerlySerializedAs("bundleCollisionWoodHit")]
		[SerializeField]
		private BundleDataObject[] m_bundleCollisionWoodHit;

		[HideInInspector]
		public AudioSource[] collisionWoodHit;

		[FormerlySerializedAs("bundleCollisionWoodDamage")]
		[SerializeField]
		private BundleDataObject[] m_bundleCollisionWoodDamage;

		[HideInInspector]
		public AudioSource[] collisionWoodDamage;

		[FormerlySerializedAs("bundleCollisionWoodDestroy")]
		[SerializeField]
		private BundleDataObject[] m_bundleCollisionWoodDestroy;

		[HideInInspector]
		public AudioSource[] collisionWoodDestroy;

		[FormerlySerializedAs("bundleTutorialIn")]
		[SerializeField]
		private BundleDataObject m_bundleTutorialIn;

		[HideInInspector]
		public AudioSource tutorialIn;

		[FormerlySerializedAs("bundleTutorialOut")]
		[SerializeField]
		private BundleDataObject m_bundleTutorialOut;

		[HideInInspector]
		public AudioSource tutorialOut;

		[FormerlySerializedAs("bundleTutorialFlip")]
		[SerializeField]
		private BundleDataObject m_bundleTutorialFlip;

		[HideInInspector]
		public AudioSource tutorialFlip;

		[FormerlySerializedAs("bundleCameraZoomIn")]
		[SerializeField]
		private BundleDataObject m_bundleCameraZoomIn;

		[HideInInspector]
		public AudioSource cameraZoomIn;

		[FormerlySerializedAs("bundleCameraZoomOut")]
		[SerializeField]
		private BundleDataObject m_bundleCameraZoomOut;

		[HideInInspector]
		public AudioSource cameraZoomOut;

		[FormerlySerializedAs("bundleJokerLevelUnlocked")]
		[SerializeField]
		private BundleDataObject m_bundleJokerLevelUnlocked;

		[HideInInspector]
		public AudioSource jokerLevelUnlocked;

		[FormerlySerializedAs("bundleSandboxLevelUnlocked")]
		[SerializeField]
		private BundleDataObject m_bundleSandboxLevelUnlocked;

		[HideInInspector]
		public AudioSource sandboxLevelUnlocked;

		[FormerlySerializedAs("bundleBirdWakeUp")]
		[SerializeField]
		private BundleDataObject m_bundleBirdWakeUp;

		[HideInInspector]
		public AudioSource birdWakeUp;

		[FormerlySerializedAs("bundleBirdShot")]
		[SerializeField]
		private BundleDataObject m_bundleBirdShot;

		[HideInInspector]
		public AudioSource birdShot;

		[FormerlySerializedAs("bundleSlingshotStretched")]
		[SerializeField]
		private BundleDataObject m_bundleSlingshotStretched;

		[HideInInspector]
		public AudioSource slingshotStretched;

		[FormerlySerializedAs("bundlePartSlideOnIceLoop")]
		[SerializeField]
		private BundleDataObject[] m_bundlePartSlideOnIceLoop;

		[HideInInspector]
		public AudioSource[] partSlideOnIceLoop;

		[FormerlySerializedAs("bundleMotorWheelOnIceStart")]
		[SerializeField]
		private BundleDataObject m_bundleMotorWheelOnIceStart;

		[HideInInspector]
		public AudioSource motorWheelOnIceStart;

		[FormerlySerializedAs("bundleMotorWheelOnIceLoop")]
		[SerializeField]
		private BundleDataObject m_bundleMotorWheelOnIceLoop;

		[HideInInspector]
		public AudioSource motorWheelOnIceLoop;

		[FormerlySerializedAs("bundleGearboxSwitch")]
		[SerializeField]
		private BundleDataObject m_bundleGearboxSwitch;

		[HideInInspector]
		public AudioSource gearboxSwitch;

		[FormerlySerializedAs("bundleEnvironmentFanStart")]
		[SerializeField]
		private BundleDataObject m_bundleEnvironmentFanStart;

		[HideInInspector]
		public AudioSource environmentFanStart;

		[FormerlySerializedAs("bundleEnvironmentFanLoop")]
		[SerializeField]
		private BundleDataObject m_bundleEnvironmentFanLoop;

		[HideInInspector]
		public AudioSource environmentFanLoop;

		[FormerlySerializedAs("bundleToggleNightVision")]
		[SerializeField]
		private BundleDataObject m_bundleToggleNightVision;

		[HideInInspector]
		public AudioSource toggleNightVision;

		[FormerlySerializedAs("bundleToggleLamp")]
		[SerializeField]
		private BundleDataObject m_bundleToggleLamp;

		[HideInInspector]
		public AudioSource toggleLamp;

		[FormerlySerializedAs("bundleAncientPigDisappear")]
		[SerializeField]
		private BundleDataObject m_bundleAncientPigDisappear;

		[HideInInspector]
		public AudioSource ancientPigDisappear;

		[FormerlySerializedAs("bundleGoldenPigHit")]
		[SerializeField]
		private BundleDataObject[] m_bundleGoldenPigHit;

		[HideInInspector]
		public AudioSource[] goldenPigHit;

		[FormerlySerializedAs("bundleGoldenPigRoll")]
		[SerializeField]
		private BundleDataObject m_bundleGoldenPigRoll;

		[HideInInspector]
		public AudioSource goldenPigRoll;

		[FormerlySerializedAs("bundleSecretStatueFound")]
		[SerializeField]
		private BundleDataObject m_bundleSecretStatueFound;

		[HideInInspector]
		public AudioSource secretStatueFound;

		[FormerlySerializedAs("bundlePigFall")]
		[SerializeField]
		private BundleDataObject m_bundlePigFall;

		[HideInInspector]
		public AudioSource pigFall;

		[FormerlySerializedAs("bundleBridgeBreak")]
		[SerializeField]
		private BundleDataObject m_bundleBridgeBreak;

		[HideInInspector]
		public AudioSource bridgeBreak;

		[FormerlySerializedAs("bundlePressureButtonClick")]
		[SerializeField]
		private BundleDataObject m_bundlePressureButtonClick;

		[HideInInspector]
		public AudioSource pressureButtonClick;

		[FormerlySerializedAs("bundlePressureButtonRelease")]
		[SerializeField]
		private BundleDataObject m_bundlePressureButtonRelease;

		[HideInInspector]
		public AudioSource pressureButtonRelease;

		[FormerlySerializedAs("bundleCollisionRockBreak")]
		[SerializeField]
		private BundleDataObject[] m_bundleCollisionRockBreak;

		[HideInInspector]
		public AudioSource[] collisionRockBreak;

		[FormerlySerializedAs("bundleSnoutCoinHit")]
		[SerializeField]
		private BundleDataObject[] m_bundleSnoutCoinHit;

		[HideInInspector]
		public AudioSource[] snoutCoinHit;

		[FormerlySerializedAs("bundleSnoutCoinFly")]
		[SerializeField]
		private BundleDataObject[] m_bundleSnoutCoinFly;

		[HideInInspector]
		public AudioSource[] snoutCoinFly;

		[FormerlySerializedAs("bundleSnoutCoinPurchase")]
		[SerializeField]
		private BundleDataObject m_bundleSnoutCoinPurchase;

		[HideInInspector]
		public AudioSource snoutCoinPurchase;

		[FormerlySerializedAs("bundleSnoutCoinIntro")]
		[SerializeField]
		private BundleDataObject m_bundleSnoutCoinIntro;

		[HideInInspector]
		public AudioSource snoutCoinIntro;

		[FormerlySerializedAs("bundleSnoutCoinUse")]
		[SerializeField]
		private BundleDataObject m_bundleSnoutCoinUse;

		[HideInInspector]
		public AudioSource snoutCoinUse;

		[FormerlySerializedAs("bundleSnoutCoinUnlock")]
		[SerializeField]
		private BundleDataObject m_bundleSnoutCoinUnlock;

		[HideInInspector]
		public AudioSource snoutCoinUnlock;

		[FormerlySerializedAs("bundleInactiveButton")]
		[SerializeField]
		private BundleDataObject m_bundleInactiveButton;

		[HideInInspector]
		public AudioSource inactiveButton;

		[FormerlySerializedAs("bundleToggleEpisode")]
		[SerializeField]
		private BundleDataObject m_bundleToggleEpisode;

		[HideInInspector]
		public AudioSource toggleEpisode;

		[FormerlySerializedAs("bundleSnoutCoinCounterLoop")]
		[SerializeField]
		private BundleDataObject m_bundleSnoutCoinCounterLoop;

		[HideInInspector]
		public AudioSource snoutCoinCounterLoop;

		[FormerlySerializedAs("bundleCraftAmbience")]
		[SerializeField]
		private BundleDataObject m_bundleCraftAmbience;

		[HideInInspector]
		public AudioSource craftAmbience;

		[FormerlySerializedAs("bundleCraftEmpty")]
		[SerializeField]
		private BundleDataObject m_bundleCraftEmpty;

		[HideInInspector]
		public AudioSource craftEmpty;

		[FormerlySerializedAs("bundleCraftLeverCrank")]
		[SerializeField]
		private BundleDataObject m_bundleCraftLeverCrank;

		[HideInInspector]
		public AudioSource craftLeverCrank;

		[FormerlySerializedAs("bundleMachineIdles")]
		[SerializeField]
		private BundleDataObject[] m_bundleMachineIdles;

		[HideInInspector]
		public AudioSource[] machineIdles;

		[FormerlySerializedAs("bundleMachineIntro")]
		[SerializeField]
		private BundleDataObject m_bundleMachineIntro;

		[HideInInspector]
		public AudioSource machineIntro;

		[FormerlySerializedAs("bundleCraftPart")]
		[SerializeField]
		private BundleDataObject m_bundleCraftPart;

		[HideInInspector]
		public AudioSource craftPart;

		[FormerlySerializedAs("bundleEjectScrap")]
		[SerializeField]
		private BundleDataObject m_bundleEjectScrap;

		[HideInInspector]
		public AudioSource ejectScrap;

		[FormerlySerializedAs("bundleEjectScrapButton")]
		[SerializeField]
		private BundleDataObject m_bundleEjectScrapButton;

		[HideInInspector]
		public AudioSource ejectScrapButton;

		[FormerlySerializedAs("bundleInsertScrap")]
		[SerializeField]
		private BundleDataObject m_bundleInsertScrap;

		[HideInInspector]
		public AudioSource insertScrap;

		[FormerlySerializedAs("bundleLightBulb")]
		[SerializeField]
		private BundleDataObject m_bundleLightBulb;

		[HideInInspector]
		public AudioSource lightBulb;

		[FormerlySerializedAs("bundlePullChain")]
		[SerializeField]
		private BundleDataObject m_bundlePullChain;

		[HideInInspector]
		public AudioSource pullChain;

		[FormerlySerializedAs("bundleReleaseChain")]
		[SerializeField]
		private BundleDataObject m_bundleReleaseChain;

		[HideInInspector]
		public AudioSource releaseChain;

		[FormerlySerializedAs("bundleGoldenCrateHits")]
		[SerializeField]
		private BundleDataObject[] m_bundleGoldenCrateHits;

		[HideInInspector]
		public AudioSource[] goldenCrateHits;

		[FormerlySerializedAs("bundleMetalCrateHits")]
		[SerializeField]
		private BundleDataObject[] m_bundleMetalCrateHits;

		[HideInInspector]
		public AudioSource[] metalCrateHits;

		[FormerlySerializedAs("bundleWoodenCrateHits")]
		[SerializeField]
		private BundleDataObject[] m_bundleWoodenCrateHits;

		[HideInInspector]
		public AudioSource[] woodenCrateHits;

		[FormerlySerializedAs("bundleSalvagePart")]
		[SerializeField]
		private BundleDataObject m_bundleSalvagePart;

		[HideInInspector]
		public AudioSource salvagePart;

		[FormerlySerializedAs("bundleBellowsFarts")]
		[SerializeField]
		private BundleDataObject[] m_bundleBellowsFarts;

		[HideInInspector]
		public AudioSource[] bellowsFarts;

		[FormerlySerializedAs("bundleAlienEngineLoop")]
		[SerializeField]
		private BundleDataObject m_bundleAlienEngineLoop;

		[HideInInspector]
		public AudioSource alienEngineLoop;

		[FormerlySerializedAs("bundleGiftTNTExplosion")]
		[SerializeField]
		private BundleDataObject m_bundleGiftTNTExplosion;

		[HideInInspector]
		public AudioSource giftTNTExplosion;

		[FormerlySerializedAs("bundleCratePillowHit")]
		[SerializeField]
		private BundleDataObject[] m_bundleCratePillowHit;

		[HideInInspector]
		public AudioSource[] cratePillowHit;

		[FormerlySerializedAs("bundlePillowDrops")]
		[SerializeField]
		private BundleDataObject[] m_bundlePillowDrops;

		[HideInInspector]
		public AudioSource[] pillowDrops;

		[FormerlySerializedAs("bundleNutFly")]
		[SerializeField]
		private BundleDataObject[] m_bundleNutFly;

		[HideInInspector]
		public AudioSource[] nutFly;

		[FormerlySerializedAs("bundleNutHit")]
		[SerializeField]
		private BundleDataObject[] m_bundleNutHit;

		[HideInInspector]
		public AudioSource[] nutHit;

		[FormerlySerializedAs("bundleLootcrateEpicWow")]
		[SerializeField]
		private BundleDataObject m_bundleLootcrateEpicWow;

		[HideInInspector]
		public AudioSource lootcrateEpicWow;

		[FormerlySerializedAs("bundlePartCraftedJingle")]
		[SerializeField]
		private BundleDataObject m_bundlePartCraftedJingle;

		[HideInInspector]
		public AudioSource partCraftedJingle;

		[FormerlySerializedAs("bundleRewardBounce")]
		[SerializeField]
		private BundleDataObject[] m_bundleRewardBounce;

		[HideInInspector]
		public AudioSource[] rewardBounce;

		[FormerlySerializedAs("bundleLootWheelTickSounds")]
		[SerializeField]
		private BundleDataObject[] m_bundleLootWheelTickSounds;

		[HideInInspector]
		public AudioSource[] lootWheelTickSounds;

		[FormerlySerializedAs("bundleLootWheelJackPot")]
		[SerializeField]
		private BundleDataObject m_bundleLootWheelJackPot;

		[HideInInspector]
		public AudioSource lootWheelJackPot;

		[FormerlySerializedAs("bundleLootWheelPrizeFly")]
		[SerializeField]
		private BundleDataObject m_bundleLootWheelPrizeFly;

		[HideInInspector]
		public AudioSource lootWheelPrizeFly;

		[FormerlySerializedAs("bundleLootWheelStarExplosion")]
		[SerializeField]
		private BundleDataObject m_bundleLootWheelStarExplosion;

		[HideInInspector]
		public AudioSource lootWheelStarExplosion;

		[FormerlySerializedAs("bundleConfetti")]
		[SerializeField]
		private BundleDataObject m_bundleConfetti;

		[HideInInspector]
		public AudioSource confetti;

		[FormerlySerializedAs("bundleRefereePigFall")]
		[SerializeField]
		private BundleDataObject m_bundleRefereePigFall;

		[HideInInspector]
		public AudioSource refereePigFall;

		[FormerlySerializedAs("bundleRefereePigFallImpact")]
		[SerializeField]
		private BundleDataObject m_bundleRefereePigFallImpact;

		[HideInInspector]
		public AudioSource refereePigFallImpact;

		[FormerlySerializedAs("bundleRefereePigFlag")]
		[SerializeField]
		private BundleDataObject m_bundleRefereePigFlag;

		[HideInInspector]
		public AudioSource refereePigFlag;

		[FormerlySerializedAs("bundleRefereePigImpact")]
		[SerializeField]
		private BundleDataObject m_bundleRefereePigImpact;

		[HideInInspector]
		public AudioSource refereePigImpact;

		[FormerlySerializedAs("bundleRefereePigWhistle")]
		[SerializeField]
		private BundleDataObject m_bundleRefereePigWhistle;

		[HideInInspector]
		public AudioSource refereePigWhistle;

		[FormerlySerializedAs("bundleSafeDrop")]
		[SerializeField]
		private BundleDataObject m_bundleSafeDrop;

		[HideInInspector]
		public AudioSource safeDrop;

		[FormerlySerializedAs("bundleScoreCountDown")]
		[SerializeField]
		private BundleDataObject[] m_bundleScoreCountDown;

		[HideInInspector]
		public AudioSource[] scoreCountDown;

		[FormerlySerializedAs("bundleScoreCountUp")]
		[SerializeField]
		private BundleDataObject[] m_bundleScoreCountUp;

		[HideInInspector]
		public AudioSource[] scoreCountUp;

		[FormerlySerializedAs("bundleWinTrumpet")]
		[SerializeField]
		private BundleDataObject[] m_bundleWinTrumpet;

		[HideInInspector]
		public AudioSource[] winTrumpet;

		[FormerlySerializedAs("bundleYouWinPillowAppear")]
		[SerializeField]
		private BundleDataObject m_bundleYouWinPillowAppear;

		[HideInInspector]
		public AudioSource youWinPillowAppear;

		[FormerlySerializedAs("bundleXPGain")]
		[SerializeField]
		private BundleDataObject[] m_bundleXPGain;

		[HideInInspector]
		public AudioSource[] xpGain;

		[FormerlySerializedAs("bundleGhostBalloonPop")]
		[SerializeField]
		private BundleDataObject[] m_bundleGhostBalloonPop;

		[HideInInspector]
		public AudioSource[] ghostBalloonPop;

		[FormerlySerializedAs("bundleGhostBalloonWail")]
		[SerializeField]
		private BundleDataObject[] m_bundleGhostBalloonWail;

		[HideInInspector]
		public AudioSource[] ghostBalloonWail;

		[FormerlySerializedAs("bundleMarbleCrateHits")]
		[SerializeField]
		private BundleDataObject[] m_bundleMarbleCrateHits;

		[HideInInspector]
		public AudioSource[] marbleCrateHits;

		[FormerlySerializedAs("bundleGlassCrateHits")]
		[SerializeField]
		private BundleDataObject[] m_bundleGlassCrateHits;

		[HideInInspector]
		public AudioSource[] glassCrateHits;

		[FormerlySerializedAs("bundleTimeBombAlarm")]
		[SerializeField]
		private BundleDataObject[] m_bundleTimeBombAlarm;

		[HideInInspector]
		public AudioSource[] timeBombAlarm;

		[FormerlySerializedAs("bundleAlienLaserFire")]
		[SerializeField]
		private BundleDataObject[] m_bundleAlienLaserFire;

		[HideInInspector]
		public AudioSource[] alienLaserFire;

		[FormerlySerializedAs("bundleAlienFan")]
		[SerializeField]
		private BundleDataObject m_bundleAlienFan;

		[HideInInspector]
		public AudioSource alienFan;

		[FormerlySerializedAs("bundleAlienRotor")]
		[SerializeField]
		private BundleDataObject m_bundleAlienRotor;

		[HideInInspector]
		public AudioSource alienRotor;

		[FormerlySerializedAs("bundleJingleBell")]
		[SerializeField]
		private BundleDataObject m_bundleJingleBell;

		[HideInInspector]
		public AudioSource jingleBell;

		[FormerlySerializedAs("bundleAlienSodaBottleStart")]
		[SerializeField]
		private BundleDataObject m_bundleAlienSodaBottleStart;

		[HideInInspector]
		public AudioSource alienSodaBottleStart;

		[FormerlySerializedAs("bundleAlienSodaBottleLoop")]
		[SerializeField]
		private BundleDataObject m_bundleAlienSodaBottleLoop;

		[HideInInspector]
		public AudioSource alienSodaBottleLoop;

		[FormerlySerializedAs("bundleAlienBeepBoop")]
		[SerializeField]
		private BundleDataObject m_bundleAlienBeepBoop;

		[HideInInspector]
		public AudioSource alienBeepBoop;

		[FormerlySerializedAs("bundleAlienLanguage")]
		[SerializeField]
		private BundleDataObject[] m_bundleAlienLanguage;

		[HideInInspector]
		public AudioSource[] alienLanguage;

		[FormerlySerializedAs("bundleAlienMachineReveal")]
		[SerializeField]
		private BundleDataObject m_bundleAlienMachineReveal;

		[HideInInspector]
		public AudioSource alienMachineReveal;

		[FormerlySerializedAs("bundleCraftingSlime")]
		[SerializeField]
		private BundleDataObject m_bundleCraftingSlime;

		[HideInInspector]
		public AudioSource craftingSlime;

		[FormerlySerializedAs("bundleAlienBellows")]
		[SerializeField]
		private BundleDataObject[] m_bundleAlienBellows;

		[HideInInspector]
		public AudioSource[] alienBellows;

		[FormerlySerializedAs("bundleAlienPunch")]
		[SerializeField]
		private BundleDataObject m_bundleAlienPunch;

		[HideInInspector]
		public AudioSource alienPunch;

		[FormerlySerializedAs("bundleScoreAnticipation")]
		[SerializeField]
		private BundleDataObject[] m_bundleScoreAnticipation;

		[HideInInspector]
		public AudioSource[] scoreAnticipation;

		[FormerlySerializedAs("bundleScoreImpact")]
		[SerializeField]
		private BundleDataObject m_bundleScoreImpact;

		[HideInInspector]
		public AudioSource scoreImpact;

		private Dictionary<string, AudioSource> loadedSources;
	}
}
