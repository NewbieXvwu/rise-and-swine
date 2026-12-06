#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using RiseAndSwine.Levels;
using RiseAndSwine.Presentation;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Edit mode checks of the light pool's order
	/// (PointLightContainer.SortInCreationOrder) for LightPoolOrderTests, which
	/// lives in an asmdef and calls these through reflection. Each returns what
	/// went wrong, or null. The objects are hidden, never saved and destroyed
	/// before it returns; PointLightSource has no Awake, OnEnable or Start.
	/// </summary>
	/// <remarks>
	/// No level and no game code runs here; the replay compares a loaded
	/// level's pool with the original game's (PhysicsReplay.RequireLoadLightPool).
	/// CheckRetailPools makes the lights in the order the retail trace says the
	/// original game made them (docs/research/retail-light-order.md), with
	/// Unity's own Instantiate and the loader's own marking. It proves that the
	/// creation key and the sort turn that creation order into the original
	/// game's pools. It does not prove that the game makes them in that order:
	/// the order of LightManager's lights within one batch still follows Unity
	/// 6.7's unsorted query for their owners (TNT, TNT boxes, rockets), a known
	/// difference left for a later change.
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

		// The key is taken when Unity makes the object: a copy made inactive and
		// woken later still sorts by when it was made and gets the record being
		// loaded then, not its original's; the lights of one copy are made in
		// hierarchy order (the running contraption is one copy of the built one,
		// and the original game listed its light parts last built first); and
		// the loader's mark gives a copy's lights their record whenever the copy
		// was made.
		public static string CheckKeyIsTakenWhenMade()
		{
			var made = new List<GameObject>();
			int outer = PointLightSource.RecordBeingLoaded;
			try
			{
				GameObject template = Make(made, "Template", null);
				template.SetActive(false);
				Make(made, "First", template.transform);
				Make(made, "Second", template.transform);
				template.GetComponent<PointLightSource>().SetLoaderRecord(TemplateRecord);

				PointLightSource.RecordBeingLoaded = LoadingRecord;
				GameObject during = Copy(made, template);
				PointLightSource.RecordBeingLoaded = PointLightSource.CreatedAfterLoad;
				GameObject after = Copy(made, template);
				after.SetActive(true);
				during.SetActive(true);

				PointLightSource[] duringLights = during.GetComponentsInChildren<PointLightSource>(true);
				PointLightSource[] afterLights = after.GetComponentsInChildren<PointLightSource>(true);
				if (duringLights.Any(light => light.CreationRecord != LoadingRecord))
				{
					return "A copy made while record " + LoadingRecord + " loaded has records " + Records(duringLights) + ", not the record being loaded, " + LoadingRecord + ".";
				}
				if (afterLights.Any(light => light.CreationRecord != PointLightSource.CreatedAfterLoad))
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
				return markedLights.All(light => light.CreationRecord == MarkedRecord) ? null
					: "A copy that LevelLoader.MarkTemplate marked with record " + MarkedRecord + " has records " + Records(markedLights) + ".";
			}
			finally
			{
				PointLightSource.RecordBeingLoaded = outer;
				Destroy(made);
			}
		}

		// episode_6_level_30 as the retail player went through it: loader
		// lights at records 3, 93 and 96, StartPointLight made while
		// LevelManager's record 24 loads, a contraption with a point light at
		// (2,0) and three red rockets; first Running, back to Building, Running
		// again, then a full reload that restores the saved contraption in
		// record 24 before StartPointLight. Then episode_6_level_32, whose TNT
		// boxes get a light on every Running that stays on them.
		//
		// The lights are made in the retail order, by hand: LightManager's
		// batches (pig, TNT parts, TNT boxes, rockets) each in the order the
		// original game's query returned the owners, newest first. So this
		// proves the key and the sort, given that creation order; the game's
		// own creation order within a batch is not checked (see the class).
		public static string CheckRetailPools()
		{
			var made = new List<GameObject>();
			var problems = new List<string>();
			int outer = PointLightSource.RecordBeingLoaded;
			try
			{
				LoadLevel30(restored: false);
				Expect("load", "r96 > r93 > Start > r3");

				// The player builds the contraption: its light part is the
				// newest light.
				GameObject built = Make(made, "Contraption", null, light: false);
				Make(made, "PointLight(2,0)", built.transform);
				foreach (string part in new[] { "RedRocket(0,1)", "RedRocket(1,0)", "RedRocket(3,0)", "Pig" })
				{
					Make(made, part + " part", built.transform, light: false);
				}

				GameObject running = Run(built, "RedRocket(3,0)", "RedRocket(1,0)", "RedRocket(0,1)");
				Expect("Running", "RedRocket(0,1) > RedRocket(1,0) > RedRocket(3,0) > Pig > PointLight(2,0) > r96 > r93 > Start > r3");

				// Back to Building: the running contraption goes, the built one
				// shows again.
				Object.DestroyImmediate(running);
				built.SetActive(true);
				Expect("retry", "PointLight(2,0) > r96 > r93 > Start > r3");

				Run(built, "RedRocket(3,0)", "RedRocket(1,0)", "RedRocket(0,1)");
				Expect("second Running", "RedRocket(0,1) > RedRocket(1,0) > RedRocket(3,0) > Pig > PointLight(2,0) > r96 > r93 > Start > r3");

				// Full reload: the level is made again, and LevelManager's
				// OnDataLoaded restores the saved contraption.
				Destroy(made);
				LoadLevel30(restored: true);
				Expect("reload, retry", "r96 > r93 > Start > PointLight(2,0) > r3");

				// episode_6_level_32: TNT boxes at records 4 to 7 without a light
				// of their own, LevelManager at record 22.
				Destroy(made);
				var boxes = new List<GameObject>();
				for (int record = 0; record <= Level32Statue; record++)
				{
					PointLightSource.RecordBeingLoaded = record;
					if (record == Level32Goal || record == Level32Statue)
					{
						LoadRecord(made, record, light: true);
					}
					else if (record >= Level32FirstBox && record <= Level32LastBox)
					{
						boxes.Add(LoadRecord(made, record, light: false));
					}
					else if (record == Level32LevelManager)
					{
						LoadRecord(made, record, light: false);
						Make(made, "Start", null);
					}
				}
				PointLightSource.RecordBeingLoaded = PointLightSource.CreatedAfterLoad;
				GameObject tntBuilt = Make(made, "Contraption", null, light: false);
				Make(made, "TNT(1,0) part", tntBuilt.transform, light: false);
				Make(made, "Pig part", tntBuilt.transform, light: false);
				string boxLights = "box r4 > box r5 > box r6 > box r7";

				running = Run(tntBuilt, "TNT(1,0)");
				LightBoxes(boxes);
				Expect("episode_6_level_32 Running", boxLights + " > TNT(1,0) > Pig > r30 > Start > r3");

				Object.DestroyImmediate(running);
				tntBuilt.SetActive(true);
				Expect("episode_6_level_32 retry", boxLights + " > r30 > Start > r3");

				Run(tntBuilt, "TNT(1,0)");
				LightBoxes(boxes);
				Expect("episode_6_level_32 second Running", boxLights + " > TNT(1,0) > Pig > " + boxLights + " > r30 > Start > r3");
				return problems.Count == 0 ? null : string.Join("\n", problems);
			}
			finally
			{
				PointLightSource.RecordBeingLoaded = outer;
				Destroy(made);
			}

			// The loader reads records 0 to 99; these are the ones with lights
			// and LevelManager's.
			void LoadLevel30(bool restored)
			{
				for (int record = 0; record < Level30Records; record++)
				{
					PointLightSource.RecordBeingLoaded = record;
					if (record == Level30Goal || record == Level30Crystal || record == Level30Statue)
					{
						LoadRecord(made, record, light: true);
					}
					else if (record == Level30LevelManager)
					{
						LoadRecord(made, record, light: false);
						if (restored)
						{
							Make(made, "PointLight(2,0)", null);
						}
						Make(made, "Start", null);
					}
				}
				PointLightSource.RecordBeingLoaded = PointLightSource.CreatedAfterLoad;
			}

			// Contraption.Clone copies the built contraption, which is then
			// hidden; LightManager lights the pig, then the given parts in that
			// order.
			GameObject Run(GameObject contraption, params string[] lit)
			{
				GameObject copy = Copy(made, contraption);
				contraption.SetActive(false);
				Make(made, "Pig", copy.transform.Find("Pig part"));
				foreach (string part in lit)
				{
					Make(made, part, copy.transform.Find(part + " part"));
				}
				return copy;
			}

			// The original game's FindObjectsOfType<TNTBox> returned the newest
			// box first.
			void LightBoxes(List<GameObject> boxes)
			{
				for (int i = boxes.Count - 1; i >= 0; i--)
				{
					Make(made, "box " + boxes[i].name, boxes[i].transform);
				}
			}

			// The pool as UpdateMeshes collects it: the lights active in the
			// hierarchy, as FindObjectsByType finds them (it skips these hidden
			// objects), sorted. GetComponentsInChildren(false) called on an
			// inactive root, such as the hidden built contraption, still returns
			// its children that are active themselves, so the filter is needed.
			void Expect(string pool, string expected)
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
