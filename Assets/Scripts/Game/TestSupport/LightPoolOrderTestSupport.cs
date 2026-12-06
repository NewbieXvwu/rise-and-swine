#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using RiseAndSwine.Levels;
using RiseAndSwine.Presentation;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	// Edit mode checks of the light pool's order
	// (PointLightContainer.SortInCreationOrder) for LightPoolOrderTests, which
	// lives in an asmdef and calls these through reflection. Each returns what
	// went wrong, or null. The objects are hidden, never saved and destroyed
	// before it returns; PointLightSource has no Awake, OnEnable or Start.
	//
	// No level and no game code runs here: the replay compares a loaded
	// level's pool with the original game's (PhysicsReplay.RequireLoadLightPool).
	// These make the creation events of the retail trace
	// (docs/research/retail-light-order.md) with Unity's own Instantiate and the
	// loader's own marking, and check that the pools come out as the original
	// game built them, also the ones after the level loaded.
	public static class LightPoolOrderTestSupport
	{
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
				template.GetComponent<PointLightSource>().SetLoaderRecord(7);

				PointLightSource.RecordBeingLoaded = 12;
				GameObject during = Copy(made, template);
				PointLightSource.RecordBeingLoaded = PointLightSource.CreatedAfterLoad;
				GameObject after = Copy(made, template);
				after.SetActive(true);
				during.SetActive(true);

				PointLightSource[] duringLights = during.GetComponentsInChildren<PointLightSource>(true);
				PointLightSource[] afterLights = after.GetComponentsInChildren<PointLightSource>(true);
				if (duringLights.Any(light => light.CreationRecord != 12))
				{
					return "A copy made while record 12 loaded has records " + Records(duringLights) + ", not 12 (its original has 7).";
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
				LevelLoader.MarkTemplate(40, marked);
				PointLightSource[] markedLights = marked.GetComponentsInChildren<PointLightSource>(true);
				return markedLights.All(light => light.CreationRecord == 40) ? null
					: "A copy that LevelLoader.MarkTemplate marked with record 40 has records " + Records(markedLights) + ".";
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
		// boxes get a light on every Running that stays on them. LightManager
		// makes its lights batch by batch (pig, TNT parts, TNT boxes, rockets),
		// each batch in the order the original game's query returned the
		// owners, newest first; this makes them in that order.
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
				for (int record = 0; record <= 30; record++)
				{
					PointLightSource.RecordBeingLoaded = record;
					if (record == 3 || record == 30)
					{
						MarkedRecord(made, record, light: true);
					}
					else if (record >= 4 && record <= 7)
					{
						boxes.Add(MarkedRecord(made, record, light: false));
					}
					else if (record == 22)
					{
						MarkedRecord(made, record, light: false);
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
				for (int record = 0; record < 100; record++)
				{
					PointLightSource.RecordBeingLoaded = record;
					if (record == 3 || record == 93 || record == 96)
					{
						MarkedRecord(made, record, light: true);
					}
					else if (record == 24)
					{
						MarkedRecord(made, record, light: false);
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

			// The pool as UpdateMeshes collects it: the active lights, sorted.
			void Expect(string pool, string expected)
			{
				var lights = made.Where(root => root != null)
					.SelectMany(root => root.GetComponentsInChildren<PointLightSource>(false))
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
		private static GameObject MarkedRecord(List<GameObject> made, int record, bool light)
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
