#if UNITY_EDITOR
using System.IO;
using System.Text;
using RiseAndSwine.Levels;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>The level data tests' entry points into the game code.</summary>
	// The LevelData EditMode tests live in an asmdef, and an asmdef cannot
	// reference the predefined Assembly-CSharp. These are their entry points,
	// called through reflection. It is editor-only, so players never see it.
	public static class LevelDataTestSupport
	{
		// Reads one ObjectDeserializer payload from a level onto a TimeChallenge,
		// as LevelLoader.ReadPrefabOverrides does for the prefab instance, and
		// returns the challenge's limit. The object is hidden, never saved and
		// destroyed before this returns. TimeChallenge does not run in Edit mode,
		// so its Awake and OnDestroy (the static challenge list) are not called.
		public static float ReadTimeChallengeLimit(string objectName, byte[] payload)
		{
			GameObject gameObject = EditorUtility.CreateGameObjectWithHideFlags(objectName, HideFlags.HideAndDontSave);
			try
			{
				TimeChallenge challenge = gameObject.AddComponent<TimeChallenge>();
				using (MemoryStream memoryStream = new MemoryStream(payload))
				{
					using (StreamReader streamReader = new StreamReader(memoryStream, Encoding.UTF8))
					{
						ObjectDeserializer.ReadFile(gameObject, new ObjectDeserializer.ObjectReader(streamReader, null));
					}
				}
				return challenge.TimeLimit();
			}
			finally
			{
				Object.DestroyImmediate(gameObject);
			}
		}

		// The limit Unity reads from a prefab asset; loading an asset runs no script.
		public static float PrefabTimeChallengeLimit(string path)
		{
			return AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<TimeChallenge>().TimeLimit();
		}
	}
}
#endif
