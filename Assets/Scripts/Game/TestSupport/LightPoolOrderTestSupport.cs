#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Edit mode checks of the light pool's creation-order keys
	/// (CreationKey.SortDescending and PointLightContainer.SortInCreationOrder)
	/// for LightPoolOrderTests, which lives in an asmdef and calls these through
	/// reflection. Each returns what went wrong, or null. The objects are
	/// hidden, never saved and destroyed before it returns; PointLightSource,
	/// TNT, TNTBox, DynamicTNTBox and Rocket have no ExecuteAlways callbacks.
	/// </summary>
	/// <remarks>
	/// No level and no game code runs here; live game execution of LightManager
	/// is checked in Play mode by PhysicsReplay.PrepareRetailLightPoolCheck and
	/// PhysicsReplay.RequireLoadLightPool. These tests construct lights and the
	/// four LightManager owner types with Unity's Instantiate and
	/// LevelLoader.MarkTemplate, sort each owner batch with the same
	/// CreationKey.SortDescending helper LightManager uses, and verify that
	/// starting from non-retail query permutations reproduces the sampled retail
	/// pools for episode_6_level_30, episode_6_level_32 and S-D across load,
	/// Running, retry, second Running, and post-reload Running -> retry.
	/// </remarks>
	public static class LightPoolOrderTestSupport
	{
		// CheckKeyIsTakenWhenMade's records: the template's own, the one being
		// loaded when the first copy is made, and the one LevelLoader marks the
		// last copy with.
		private const int TemplateRecord = 7;
		private const int LoadingRecord = 12;
		private const int MarkedRecord = 40;

		// episode_6_level_30's records in the retail trace: the goal, the
		// LevelManager, LitCrystal_02 and SecretStatue, of 100 records.
		private const int Level30Goal = 3;
		private const int Level30LevelManager = 24;
		private const int Level30Crystal = 93;
		private const int Level30Statue = 96;
		private const int Level30Records = 100;

		// episode_6_level_32's: the goal, the four TNT boxes, the LevelManager
		// and SecretStatue, its last record with a light.
		private const int Level32Goal = 3;
		private const int Level32FirstBox = 4;
		private const int Level32LastBox = 7;
		private const int Level32LevelManager = 22;
		private const int Level32Statue = 30;

		// episode_6_dark sandbox's (S-D in docs/research/retail-light-order.md):
		// LevelManager at record 54, followed by lit terrain records 74 to 82.
		private const int SandboxLevelManager = 54;
		private const int SandboxFirstLight = 74;
		private const int SandboxLastLight = 82;

		// Interleaved records for mixed four-batch owner sorting tests.
		private const int MixedFirstRecord = 10;
		private const int MixedSecondRecord = 20;
		private const int MixedThirdRecord = 30;
		private const int MixedFourthRecord = 40;

		// The key is taken when Unity makes the object: a copy made inactive and
		// woken later still sorts by when it was made and gets the record being
		// loaded then, not its original's; components of one copy are made in
		// hierarchy order (the running contraption is one copy of the built one,
		// and the original game listed its light parts last built first); and
		// the loader's mark gives a copy's keys their record whenever the copy
		// was made. Covers PointLightSource and all four LightManager owners.
		public static string CheckKeyIsTakenWhenMade()
		{
			var made = new List<GameObject>();
			int outer = CreationKey.RecordBeingLoaded;
			try
			{
				GameObject template = Make(made, "Template", null);
				template.SetActive(false);
				Make(made, "First", template.transform);
				Make(made, "Second", template.transform);
				template.GetComponent<PointLightSource>().SetLoaderRecord(TemplateRecord);

				CreationKey.RecordBeingLoaded = LoadingRecord;
				GameObject during = Copy(made, template);
				CreationKey.RecordBeingLoaded = CreationKey.CreatedAfterLoad;
				GameObject after = Copy(made, template);
				after.SetActive(true);
				during.SetActive(true);

				PointLightSource[] duringLights = during.GetComponentsInChildren<PointLightSource>(true);
				PointLightSource[] afterLights = after.GetComponentsInChildren<PointLightSource>(true);
				if (duringLights.Any(light => light.CreationRecord != LoadingRecord))
				{
					return "A copy made while record " + LoadingRecord + " loaded has records " + Records(duringLights) + ", not the record being loaded, " + LoadingRecord + ".";
				}
				if (afterLights.Any(light => light.CreationRecord != CreationKey.CreatedAfterLoad))
				{
					return "A copy made after the level loaded has records " + Records(afterLights) + ".";
				}
				foreach (PointLightSource[] copy in new[] { duringLights, afterLights })
				{
					for (int i = 1; i < copy.Length; i++)
					{
						if (copy[i].CreationSequence <= copy[i - 1].CreationSequence)
						{
							return "Instantiate made " + copy[i].name + " before " + copy[i - 1].name + " of the same copy, not in hierarchy order.";
						}
					}
				}
				if (afterLights.Min(light => light.CreationSequence) <= duringLights.Max(light => light.CreationSequence))
				{
					return "The copy woken first sorts as the newer one: the key follows waking, not making.";
				}
				// The newest copy's lights first, each copy's last light first.
				var pool = duringLights.Concat(afterLights).ToList();
				PointLightContainer.SortInCreationOrder(pool);
				var expected = afterLights.Reverse().Concat(duringLights.Reverse()).ToList();
				if (!pool.SequenceEqual(expected))
				{
					return "The pool is " + Names(pool) + ", not " + Names(expected) + ".";
				}

				GameObject marked = Copy(made, template);
				LevelLoader.MarkTemplate(MarkedRecord, marked);
				PointLightSource[] markedLights = marked.GetComponentsInChildren<PointLightSource>(true);
				if (!markedLights.All(light => light.CreationRecord == MarkedRecord))
				{
					return "A copy that LevelLoader.MarkTemplate marked with record " + MarkedRecord + " has records " + Records(markedLights) + ".";
				}

				return CheckOwnerTypeKeys(made, typeof(TNT))
					?? CheckOwnerTypeKeys(made, typeof(TNTBox))
					?? CheckOwnerTypeKeys(made, typeof(DynamicTNTBox))
					?? CheckOwnerTypeKeys(made, typeof(Rocket));
			}
			finally
			{
				CreationKey.RecordBeingLoaded = outer;
				Destroy(made);
			}
		}

		// Reproduces the sampled retail pools (docs/research/retail-light-order.md)
		// for episode_6_level_30 (three RedRockets), episode_6_level_32 (four
		// TNTBoxes + TNT), and episode_6_dark sandbox (S-D: interleaved Rockets
		// and TNTs) across load, Running, retry, second Running, and reload
		// followed by Running -> retry. Each LightManager owner query is collected
		// oldest-first (opposite retail) and sorted via CreationKey.SortDescending,
		// matching LightManager.
		public static string CheckRetailPools()
		{
			var made = new List<GameObject>();
			var problems = new List<string>();
			int outer = CreationKey.RecordBeingLoaded;
			try
			{
				// episode_6_level_30: three RedRockets cloned by Contraption.Clone.
				LoadLevel30(made, restoreSaved: false, out _);
				ExpectPool(made, problems, "episode_6_level_30 load", "r96 > r93 > Start > r3");

				GameObject built = BuildLevel30Contraption(made);
				GameObject running = RunWithLightManager(made, built);
				ExpectPool(made, problems, "episode_6_level_30 Running",
					"RedRocket(0,1) > RedRocket(1,0) > RedRocket(3,0) > Pig > PointLight(2,0) > r96 > r93 > Start > r3");

				Object.DestroyImmediate(running);
				built.SetActive(true);
				ExpectPool(made, problems, "episode_6_level_30 retry",
					"PointLight(2,0) > r96 > r93 > Start > r3");

				RunWithLightManager(made, built);
				ExpectPool(made, problems, "episode_6_level_30 second Running",
					"RedRocket(0,1) > RedRocket(1,0) > RedRocket(3,0) > Pig > PointLight(2,0) > r96 > r93 > Start > r3");

				// Full reload restores the contraption in record 24 before Start;
				// no level-owner lights persist across retry, so Running -> retry
				// returns to the restored load pool.
				Destroy(made);
				LoadLevel30(made, restoreSaved: true, out GameObject reloaded30);
				ExpectPool(made, problems, "episode_6_level_30 reload",
					"r96 > r93 > Start > PointLight(2,0) > r3");
				running = RunWithLightManager(made, reloaded30);
				Object.DestroyImmediate(running);
				reloaded30.SetActive(true);
				ExpectPool(made, problems, "episode_6_level_30 reload, retry",
					"r96 > r93 > Start > PointLight(2,0) > r3");

				// episode_6_level_32: four TNTBoxes (records 4..7) + TNT(1,0).
				Destroy(made);
				LoadLevel32(made);
				GameObject tntBuilt = BuildLevel32Contraption(made);
				string boxLights = "box r4 > box r5 > box r6 > box r7";
				ExpectPool(made, problems, "episode_6_level_32 load", "r30 > Start > r3");

				running = RunWithLightManager(made, tntBuilt);
				ExpectPool(made, problems, "episode_6_level_32 Running",
					boxLights + " > TNT(1,0) > Pig > r30 > Start > r3");

				Object.DestroyImmediate(running);
				tntBuilt.SetActive(true);
				ExpectPool(made, problems, "episode_6_level_32 retry",
					boxLights + " > r30 > Start > r3");

				RunWithLightManager(made, tntBuilt);
				ExpectPool(made, problems, "episode_6_level_32 second Running",
					boxLights + " > TNT(1,0) > Pig > " + boxLights + " > r30 > Start > r3");

				// Full reload clears the accumulated box lights back to the load
				// pool; post-reload Running adds one fresh set of box lights that
				// survive retry.
				Destroy(made);
				LoadLevel32(made);
				GameObject tntReloaded = BuildLevel32Contraption(made);
				ExpectPool(made, problems, "episode_6_level_32 reload", "r30 > Start > r3");

				running = RunWithLightManager(made, tntReloaded);
				Object.DestroyImmediate(running);
				tntReloaded.SetActive(true);
				ExpectPool(made, problems, "episode_6_level_32 reload, retry",
					boxLights + " > r30 > Start > r3");

				// episode_6_dark sandbox (S-D): interleaved Rockets and TNTs in
				// RetailLightProbe build order.
				Destroy(made);
				LoadDarkSandbox(made, restoreSaved: false, out _);
				ExpectPool(made, problems, "S-D load",
					"r82 > r81 > r80 > r79 > r78 > r77 > r76 > r75 > r74 > Start");

				GameObject sandboxBuilt = BuildDarkSandboxContraption(made);
				running = RunWithLightManager(made, sandboxBuilt);
				ExpectPool(made, problems, "S-D Running",
					"RedRocket(1,0) > Rocket(4,0) > RedRocket(-1,1) > TNT(2,0) > TNT(-1,0) > TNT(1,1) > Pig > PointLight(3,0) > r82 > r81 > r80 > r79 > r78 > r77 > r76 > r75 > r74 > Start");

				Object.DestroyImmediate(running);
				sandboxBuilt.SetActive(true);
				ExpectPool(made, problems, "S-D retry",
					"PointLight(3,0) > r82 > r81 > r80 > r79 > r78 > r77 > r76 > r75 > r74 > Start");

				RunWithLightManager(made, sandboxBuilt);
				ExpectPool(made, problems, "S-D second Running",
					"RedRocket(1,0) > Rocket(4,0) > RedRocket(-1,1) > TNT(2,0) > TNT(-1,0) > TNT(1,1) > Pig > PointLight(3,0) > r82 > r81 > r80 > r79 > r78 > r77 > r76 > r75 > r74 > Start");

				// Reload restores the saved contraption inside record 54 before
				// Start; Running -> retry destroys the running contraption without
				// leaving level-owner lights behind.
				Destroy(made);
				LoadDarkSandbox(made, restoreSaved: true, out GameObject sandboxReloaded);
				ExpectPool(made, problems, "S-D reload",
					"r82 > r81 > r80 > r79 > r78 > r77 > r76 > r75 > r74 > Start > PointLight(3,0)");
				running = RunWithLightManager(made, sandboxReloaded);
				Object.DestroyImmediate(running);
				sandboxReloaded.SetActive(true);
				ExpectPool(made, problems, "S-D reload, retry",
					"r82 > r81 > r80 > r79 > r78 > r77 > r76 > r75 > r74 > Start > PointLight(3,0)");

				return problems.Count == 0 ? null : string.Join("\n", problems);
			}
			finally
			{
				CreationKey.RecordBeingLoaded = outer;
				Destroy(made);
			}
		}

		// Verifies all four LightManager owner queries (TNT, TNTBox,
		// DynamicTNTBox, Rocket) mixed across loader records and contraption
		// build order: sorting each batch with CreationKey.SortDescending yields
		// oldest-owner-first within each batch while keeping batch boundaries
		// (Rocket > DynamicTNTBox > TNTBox > TNT > Pig) invariant under arbitrary
		// query permutations and retry accumulation.
		public static string CheckMixedBatchOrder()
		{
			var made = new List<GameObject>();
			var problems = new List<string>();
			int outer = CreationKey.RecordBeingLoaded;
			try
			{
				// Interleave TNTBox and DynamicTNTBox creation across loader records.
				CreationKey.RecordBeingLoaded = MixedFirstRecord;
				LoadOwnerRecord<TNTBox>(made, "r" + MixedFirstRecord + "_boxA");
				LoadOwnerRecord<DynamicTNTBox>(made, "r" + MixedFirstRecord + "_dynA");

				CreationKey.RecordBeingLoaded = MixedSecondRecord;
				LoadOwnerRecord<DynamicTNTBox>(made, "r" + MixedSecondRecord + "_dynB");
				LoadOwnerRecord<TNTBox>(made, "r" + MixedSecondRecord + "_boxB");

				CreationKey.RecordBeingLoaded = MixedThirdRecord;
				Make(made, "Start", null);

				CreationKey.RecordBeingLoaded = MixedFourthRecord;
				LoadOwnerRecord<DynamicTNTBox>(made, "r" + MixedFourthRecord + "_dynC");
				LoadOwnerRecord<TNTBox>(made, "r" + MixedFourthRecord + "_boxC");
				CreationKey.RecordBeingLoaded = CreationKey.CreatedAfterLoad;

				GameObject built = Make(made, "Contraption", null, light: false);
				MakePart<Rocket>(made, "roc1", built.transform);
				MakePart<TNT>(made, "tnt1", built.transform);
				Make(made, "Pig", built.transform, light: false);
				MakePart<Rocket>(made, "roc2", built.transform);
				MakePart<TNT>(made, "tnt2", built.transform);

				string boxBatch = "box r10_boxA > box r20_boxB > box r40_boxC";
				string dynBatch = "dynamic r10_dynA > dynamic r20_dynB > dynamic r40_dynC";
				string contraptionBatch = "roc1 > roc2";
				string tntBatch = "tnt1 > tnt2";

				GameObject running = RunWithLightManager(made, built, rotateInput: false);
				ExpectPool(made, problems, "mixed Running (oldest-first input)",
					contraptionBatch + " > " + dynBatch + " > " + boxBatch + " > " + tntBatch + " > Pig > Start");

				Object.DestroyImmediate(running);
				built.SetActive(true);
				ExpectPool(made, problems, "mixed retry",
					dynBatch + " > " + boxBatch + " > Start");

				// Second Running rotates each query result in a non-monotonic order
				// to prove the pool order does not depend on query ordering.
				RunWithLightManager(made, built, rotateInput: true);
				ExpectPool(made, problems, "mixed second Running (rotated input)",
					contraptionBatch + " > " + dynBatch + " > " + boxBatch + " > " + tntBatch + " > Pig > " + dynBatch + " > " + boxBatch + " > Start");

				return problems.Count == 0 ? null : string.Join("\n", problems);
			}
			finally
			{
				CreationKey.RecordBeingLoaded = outer;
				Destroy(made);
			}
		}

		private static string CheckOwnerTypeKeys(List<GameObject> made, Type ownerType)
		{
			string tag = ownerType.Name;
			GameObject template = Make(made, tag + "Template", null, light: false);
			template.SetActive(false);
			GameObject firstChild = Make(made, tag + "First", template.transform, light: false);
			firstChild.AddComponent(ownerType);
			GameObject secondChild = Make(made, tag + "Second", template.transform, light: false);
			secondChild.AddComponent(ownerType);
			LevelLoader.MarkTemplate(TemplateRecord, template);

			CreationKey.RecordBeingLoaded = LoadingRecord;
			GameObject during = Copy(made, template);
			CreationKey.RecordBeingLoaded = CreationKey.CreatedAfterLoad;
			GameObject after = Copy(made, template);
			after.SetActive(true);
			during.SetActive(true);

			ICreationOrdered[] duringOwners = during.GetComponentsInChildren<ICreationOrdered>(true);
			ICreationOrdered[] afterOwners = after.GetComponentsInChildren<ICreationOrdered>(true);
			if (duringOwners.Length != 2 || afterOwners.Length != 2)
			{
				return tag + ": expected 2 owners per copy, got " + duringOwners.Length + " and " + afterOwners.Length + ".";
			}
			if (duringOwners.Any(owner => owner.CreationKey.Record != LoadingRecord))
			{
				return tag + ": copy made during record " + LoadingRecord + " had wrong loader record.";
			}
			if (afterOwners.Any(owner => owner.CreationKey.Record != CreationKey.CreatedAfterLoad))
			{
				return tag + ": copy made after load kept a loader record.";
			}
			if (duringOwners[1].CreationKey.Sequence <= duringOwners[0].CreationKey.Sequence
				|| afterOwners[1].CreationKey.Sequence <= afterOwners[0].CreationKey.Sequence)
			{
				return tag + ": Instantiate did not create children in hierarchy order.";
			}
			if (afterOwners.Min(owner => owner.CreationKey.Sequence) <= duringOwners.Max(owner => owner.CreationKey.Sequence))
			{
				return tag + ": copy woken first sorted ahead of creation order.";
			}

			// Oldest-first input must sort to newest-first (retail FindObjectsOfType order).
			ICreationOrdered[] forward = { duringOwners[0], duringOwners[1], afterOwners[0], afterOwners[1] };
			ICreationOrdered[] scrambled = { afterOwners[0], duringOwners[0], afterOwners[1], duringOwners[1] };
			CreationKey.SortDescending(forward);
			CreationKey.SortDescending(scrambled);
			ICreationOrdered[] expected = { afterOwners[1], afterOwners[0], duringOwners[1], duringOwners[0] };
			if (!forward.SequenceEqual(expected) || !scrambled.SequenceEqual(expected))
			{
				return tag + ": CreationKey.SortDescending did not recover newest-owner-first order.";
			}

			GameObject marked = Copy(made, template);
			LevelLoader.MarkTemplate(MarkedRecord, marked);
			if (!marked.GetComponentsInChildren<ICreationOrdered>(true).All(owner => owner.CreationKey.Record == MarkedRecord))
			{
				return tag + ": LevelLoader.MarkTemplate did not update CreationKey.Record.";
			}
			return null;
		}

		// The cold load has no saved contraption; the full reload restores the
		// one saved in the first Running during the LevelManager record, before
		// Start (docs/research/retail-light-order.md). Restoring it on the cold
		// load too would leave it beside the contraption the player builds.
		private static void LoadLevel30(List<GameObject> made, bool restoreSaved, out GameObject restoredContraption)
		{
			restoredContraption = null;
			for (int record = 0; record < Level30Records; record++)
			{
				CreationKey.RecordBeingLoaded = record;
				if (record == Level30Goal || record == Level30Crystal || record == Level30Statue)
				{
					LoadRecord(made, record, light: true);
				}
				else if (record == Level30LevelManager)
				{
					LoadRecord(made, record, light: false);
					if (restoreSaved)
					{
						restoredContraption = BuildLevel30Contraption(made);
					}
					Make(made, "Start", null);
				}
			}
			CreationKey.RecordBeingLoaded = CreationKey.CreatedAfterLoad;
		}

		private static GameObject BuildLevel30Contraption(List<GameObject> made)
		{
			GameObject built = Make(made, "Contraption", null, light: false);
			Make(made, "PointLight(2,0)", built.transform);
			MakePart<Rocket>(made, "RedRocket(0,1)", built.transform);
			MakePart<Rocket>(made, "RedRocket(1,0)", built.transform);
			MakePart<Rocket>(made, "RedRocket(3,0)", built.transform);
			Make(made, "Pig", built.transform, light: false);
			return built;
		}

		private static void LoadLevel32(List<GameObject> made)
		{
			for (int record = 0; record <= Level32Statue; record++)
			{
				CreationKey.RecordBeingLoaded = record;
				if (record == Level32Goal || record == Level32Statue)
				{
					LoadRecord(made, record, light: true);
				}
				else if (record >= Level32FirstBox && record <= Level32LastBox)
				{
					LoadOwnerRecord<TNTBox>(made, "r" + record);
				}
				else if (record == Level32LevelManager)
				{
					LoadRecord(made, record, light: false);
					Make(made, "Start", null);
				}
			}
			CreationKey.RecordBeingLoaded = CreationKey.CreatedAfterLoad;
		}

		private static GameObject BuildLevel32Contraption(List<GameObject> made)
		{
			GameObject built = Make(made, "Contraption", null, light: false);
			MakePart<TNT>(made, "TNT(1,0)", built.transform);
			Make(made, "Pig", built.transform, light: false);
			return built;
		}

		// Restores the saved contraption only on the full reload, as LoadLevel30.
		private static void LoadDarkSandbox(List<GameObject> made, bool restoreSaved, out GameObject restoredContraption)
		{
			restoredContraption = null;
			for (int record = 0; record <= SandboxLastLight; record++)
			{
				CreationKey.RecordBeingLoaded = record;
				if (record == SandboxLevelManager)
				{
					LoadRecord(made, record, light: false);
					if (restoreSaved)
					{
						restoredContraption = BuildDarkSandboxContraption(made);
					}
					Make(made, "Start", null);
				}
				else if (record >= SandboxFirstLight && record <= SandboxLastLight)
				{
					LoadRecord(made, record, light: true);
				}
			}
			CreationKey.RecordBeingLoaded = CreationKey.CreatedAfterLoad;
		}

		private static GameObject BuildDarkSandboxContraption(List<GameObject> made)
		{
			GameObject built = Make(made, "Contraption", null, light: false);
			Make(made, "Pig", built.transform, light: false);
			MakePart<Rocket>(made, "RedRocket(1,0)", built.transform);
			MakePart<TNT>(made, "TNT(2,0)", built.transform);
			Make(made, "PointLight(3,0)", built.transform);
			MakePart<Rocket>(made, "Rocket(4,0)", built.transform);
			MakePart<TNT>(made, "TNT(-1,0)", built.transform);
			MakePart<TNT>(made, "TNT(1,1)", built.transform);
			MakePart<Rocket>(made, "RedRocket(-1,1)", built.transform);
			return built;
		}

		// Mirrors Contraption.Clone + LightManager.OnGameStateChanged(Running):
		// Pig first, then TNT, TNTBox and DynamicTNTBox (sorted per query via
		// CreationKey.SortDescending), then Rocket (likewise sorted).
		private static GameObject RunWithLightManager(List<GameObject> made, GameObject contraption, bool rotateInput = false)
		{
			GameObject copy = Copy(made, contraption);
			contraption.SetActive(false);

			Transform pig = copy.transform.Find("Pig");
			if (pig != null)
			{
				Make(made, "Pig", pig);
			}
			foreach (TNT tnt in CollectSortedOwners<TNT>(made, rotateInput))
			{
				Make(made, tnt.name, tnt.transform);
			}
			foreach (TNTBox box in CollectSortedOwners<TNTBox>(made, rotateInput))
			{
				Make(made, "box " + box.name, box.transform);
			}
			foreach (DynamicTNTBox dynamicBox in CollectSortedOwners<DynamicTNTBox>(made, rotateInput))
			{
				Make(made, "dynamic " + dynamicBox.name, dynamicBox.transform);
			}
			foreach (Rocket rocket in CollectSortedOwners<Rocket>(made, rotateInput))
			{
				Make(made, rocket.name, rocket.transform);
			}
			return copy;
		}

		private static T[] CollectSortedOwners<T>(List<GameObject> made, bool rotateInput)
			where T : MonoBehaviour, ICreationOrdered
		{
			T[] owners = made.Where(root => root != null)
				.SelectMany(root => root.GetComponentsInChildren<T>(true))
				.Where(owner => owner.gameObject.activeInHierarchy)
				.ToArray();
			if (rotateInput && owners.Length > 1)
			{
				T first = owners[0];
				Array.Copy(owners, 1, owners, 0, owners.Length - 1);
				owners[owners.Length - 1] = first;
			}
			return CreationKey.SortDescending(owners);
		}

		// The pool as UpdateMeshes collects it: the lights active in the
		// hierarchy, as FindObjectsByType finds them (it skips these hidden
		// objects), sorted. GetComponentsInChildren(false) called on an
		// inactive root, such as the hidden built contraption, still returns
		// its children that are active themselves, so the filter is needed.
		private static void ExpectPool(List<GameObject> made, List<string> problems, string pool, string expected)
		{
			var lights = made.Where(root => root != null)
				.SelectMany(root => root.GetComponentsInChildren<PointLightSource>(true))
				.Where(light => light.gameObject.activeInHierarchy)
				.ToList();
			PointLightContainer.SortInCreationOrder(lights);
			string actual = Names(lights);
			if (actual != expected)
			{
				problems.Add(pool + ": " + actual + ", the original game's " + expected);
			}
		}

		// A record's object as the loader makes it: a copy of a template,
		// marked with its record (LevelLoader.MarkTemplate).
		private static GameObject LoadRecord(List<GameObject> made, int record, bool light)
		{
			GameObject template = Make(made, "r" + record, null, light);
			template.SetActive(false);
			GameObject copy = Copy(made, template);
			copy.SetActive(true);
			LevelLoader.MarkTemplate(record, copy);
			Object.DestroyImmediate(template);
			return copy;
		}

		private static GameObject LoadOwnerRecord<T>(List<GameObject> made, string name) where T : MonoBehaviour
		{
			GameObject template = Make(made, name, null, light: false);
			template.AddComponent<T>();
			template.SetActive(false);
			GameObject copy = Copy(made, template);
			copy.SetActive(true);
			LevelLoader.MarkTemplate(CreationKey.RecordBeingLoaded, copy);
			Object.DestroyImmediate(template);
			return copy;
		}

		private static void MakePart<T>(List<GameObject> made, string name, Transform parent) where T : BasePart
		{
			GameObject part = Make(made, name, parent, light: false);
			part.AddComponent<T>();
		}

		private static GameObject Make(List<GameObject> made, string name, Transform parent, bool light = true)
		{
			GameObject gameObject = EditorUtility.CreateGameObjectWithHideFlags(name, HideFlags.HideAndDontSave);
			if (parent != null)
			{
				gameObject.transform.SetParent(parent, false);
			}
			else
			{
				made.Add(gameObject);
			}
			if (light)
			{
				gameObject.AddComponent<PointLightSource>();
			}
			return gameObject;
		}

		private static GameObject Copy(List<GameObject> made, GameObject original)
		{
			GameObject copy = Object.Instantiate(original);
			copy.name = original.name;
			foreach (Transform transform in copy.GetComponentsInChildren<Transform>(true))
			{
				transform.gameObject.hideFlags = HideFlags.HideAndDontSave;
			}
			made.Add(copy);
			return copy;
		}

		private static void Destroy(List<GameObject> made)
		{
			foreach (GameObject gameObject in made)
			{
				if (gameObject != null)
				{
					Object.DestroyImmediate(gameObject);
				}
			}
			made.Clear();
		}

		private static string Records(IEnumerable<PointLightSource> lights) =>
			string.Join(", ", lights.Select(light => light.CreationRecord));

		private static string Names(IEnumerable<PointLightSource> lights) =>
			string.Join(" > ", lights.Select(light => light.name));
	}
}
#endif
