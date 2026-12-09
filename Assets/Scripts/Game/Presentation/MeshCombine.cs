using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.Presentation
{
	public class MeshCombine : Singleton<MeshCombine>
	{
		// A combined mesh uses 16-bit indices, so a batch stays below 65535 vertices.
		private const int VERTEX_LIMIT = 65534;

		// Depths are compared in hundredths of a world unit, as whole numbers, so that
		// grounds and props at nearly the same z share a layer.
		private const float DepthUnitsPerWorldUnit = 100f;

		private void Awake()
		{
			SceneManager.sceneLoaded += OnSceneLoaded;
		}

		private void OnDestroy()
		{
			SceneManager.sceneLoaded -= OnSceneLoaded;
		}

		private void Start()
		{
			SetAsPersistant();
			CombineScene();
		}

		private void OnSceneLoaded(Scene scene, LoadSceneMode loadSceneMode)
		{
			CombineScene();
		}

		private void CombineScene()
		{
			List<List<GameObject>> grounds = FindGrounds();
			for (int i = 0; i < grounds.Count; i++)
			{
				List<GameObject> groundObjects = new List<GameObject>();
				for (int j = 0; j < grounds[i].Count; j++)
				{
					groundObjects.AddRange(FindChilds(grounds[i][j]));
				}
				List<List<GameObject>> materialGroups = SortGameObjectsByMaterial(groundObjects);
				for (int k = 0; k < materialGroups.Count; k++)
				{
					Combine(materialGroups[k].ToArray());
				}
			}
			List<List<GameObject>> props = FindProps();
			for (int l = 0; l < props.Count; l++)
			{
				List<List<GameObject>> propGroups = SortGameObjectsByMaterial(props[l]);
				for (int m = 0; m < propGroups.Count; m++)
				{
					Combine(propGroups[m].ToArray());
				}
			}
			StartCoroutine(DelayedAction(delegate
			{
				Resources.UnloadUnusedAssets();
				GC.Collect();
			}));
		}

		private List<GameObject> FindChilds(GameObject parent)
		{
			List<GameObject> children = new List<GameObject>();
			for (int i = 0; i < parent.transform.childCount; i++)
			{
				GameObject child = parent.transform.GetChild(i).gameObject;
				if (child.tag == "Static" && child.GetComponent<Renderer>() != null)
				{
					children.Add(child);
				}
				children.AddRange(FindChilds(child));
			}
			return children;
		}

		private void Combine(GameObject[] objects)
		{
			List<MeshFilter> meshFilters = new List<MeshFilter>();
			float depth = 0f;
			for (int i = 0; i < objects.Length; i++)
			{
				if (i == 0)
				{
					depth = objects[i].transform.position.z;
				}
				else
				{
					depth = (depth + objects[i].transform.position.z) * 0.5f;
				}
				MeshFilter meshFilter = objects[i].GetComponent<MeshFilter>();
				if (meshFilter != null)
				{
					meshFilters.Add(meshFilter);
				}
			}
			int vertexCount = 0;
			bool hasRemaining = true;
			while (hasRemaining)
			{
				List<MeshFilter> batch = new List<MeshFilter>();
				while (meshFilters.Count > 0 && vertexCount + meshFilters[0].sharedMesh.vertexCount < VERTEX_LIMIT)
				{
					MeshFilter meshFilter = FindMeshFilter(meshFilters, VERTEX_LIMIT - vertexCount);
					if (!(meshFilter != null))
					{
						break;
					}
					if (!batch.Contains(meshFilter))
					{
						batch.Add(meshFilter);
						vertexCount += meshFilter.sharedMesh.vertexCount;
						meshFilters.Remove(meshFilter);
					}
				}
				Combine(batch.ToArray(), depth);
				vertexCount = 0;
				hasRemaining = (meshFilters.Count > 0);
			}
		}

		private void Combine(MeshFilter[] meshFilters, float depth)
		{
			if (meshFilters.Length <= 0)
			{
				return;
			}
			CombineInstance[] combineInstances = new CombineInstance[meshFilters.Length];
			for (int i = 0; i < combineInstances.Length; i++)
			{
				meshFilters[i].transform.position -= Vector3.forward * depth;
				combineInstances[i].mesh = meshFilters[i].sharedMesh;
				combineInstances[i].transform = meshFilters[i].transform.localToWorldMatrix;
				meshFilters[i].GetComponent<Renderer>().enabled = false;
			}
			GameObject combined = new GameObject("CombinedMesh_" + meshFilters[0].GetComponent<Renderer>().sharedMaterial.name);
			combined.transform.position += Vector3.forward * depth;
			MeshFilter combinedFilter = combined.AddComponent<MeshFilter>();
			combined.AddComponent<MeshRenderer>();
			combined.GetComponent<Renderer>().sharedMaterial = meshFilters[0].GetComponent<Renderer>().sharedMaterial;
			combinedFilter.sharedMesh = new Mesh();
			combinedFilter.sharedMesh.name = "CombinedMesh";
			combinedFilter.sharedMesh.CombineMeshes(combineInstances);
			for (int j = 0; j < meshFilters.Length; j++)
			{
				if (meshFilters[j].gameObject.GetComponent<PointLightSource>() == null)
				{
					Destroy(meshFilters[j].gameObject);
				}
			}
		}

		private MeshFilter FindMeshFilter(List<MeshFilter> meshFilters, int vertexLimit)
		{
			for (int i = 0; i < meshFilters.Count; i++)
			{
				if (meshFilters[i].sharedMesh.vertexCount <= vertexLimit)
				{
					return meshFilters[i];
				}
			}
			return null;
		}

		private List<List<GameObject>> SortGameObjectsByMaterial(List<GameObject> gameObjects)
		{
			List<string> materialKeys = new List<string>();
			List<List<GameObject>> groups = new List<List<GameObject>>();
			for (int i = 0; i < gameObjects.Count; i++)
			{
				if (!(gameObjects[i].GetComponent<Renderer>() == null))
				{
					string materialKey = string.Empty;
					if (gameObjects[i].GetComponent<Renderer>().sharedMaterial.mainTexture != null)
					{
						materialKey = gameObjects[i].GetComponent<Renderer>().sharedMaterial.name + "_" + gameObjects[i].GetComponent<Renderer>().sharedMaterial.mainTexture.name;
					}
					else
					{
						materialKey = gameObjects[i].GetComponent<Renderer>().sharedMaterial.name;
					}
					if (!materialKeys.Contains(materialKey))
					{
						materialKeys.Add(materialKey);
					}
				}
			}
			for (int j = 0; j < materialKeys.Count; j++)
			{
				groups.Add(new List<GameObject>());
			}
			for (int k = 0; k < gameObjects.Count; k++)
			{
				if (!(gameObjects[k].GetComponent<Renderer>() == null))
				{
					string materialKey = string.Empty;
					if (gameObjects[k].GetComponent<Renderer>().sharedMaterial.mainTexture != null)
					{
						materialKey = gameObjects[k].GetComponent<Renderer>().sharedMaterial.name + "_" + gameObjects[k].GetComponent<Renderer>().sharedMaterial.mainTexture.name;
					}
					else
					{
						materialKey = gameObjects[k].GetComponent<Renderer>().sharedMaterial.name;
					}
					if (!groups[materialKeys.IndexOf(materialKey)].Contains(gameObjects[k]))
					{
						groups[materialKeys.IndexOf(materialKey)].Add(gameObjects[k]);
					}
				}
			}
			return groups;
		}

		private List<List<GameObject>> FindGrounds()
		{
			List<GameObject> grounds = new List<GameObject>(GameObject.FindGameObjectsWithTag("Ground"));
			List<List<GameObject>> groups = new List<List<GameObject>>();
			List<int> depths = new List<int>();
			groundDepths = new List<int>();
			groundDepths.Add(0);
			if (grounds.Count == 0)
			{
				return groups;
			}
			List<string> groundNames = new List<string>();
			for (int i = 0; i < grounds.Count; i++)
			{
				int depth = (int)(grounds[i].transform.position.z * DepthUnitsPerWorldUnit);
				bool depthKnown = false;
				for (int j = 0; j < groundDepths.Count; j++)
				{
					if (groundDepths[j] == depth)
					{
						depthKnown = true;
					}
				}
				if (!depthKnown)
				{
					int insertIndex = -1;
					for (int k = 0; k < groundDepths.Count; k++)
					{
						if (groundDepths[k] > depth)
						{
							insertIndex = k;
							break;
						}
					}
					if (insertIndex >= 0)
					{
						groundDepths.Insert(insertIndex, depth);
					}
					else
					{
						groundDepths.Add(depth);
					}
				}
				depths.Add(depth);
				if (!groundNames.Contains(GenerateGroundName(grounds[i], depth)))
				{
					groundNames.Add(GenerateGroundName(grounds[i], depth));
				}
			}
			for (int l = 0; l < groundNames.Count; l++)
			{
				groups.Add(new List<GameObject>());
			}
			for (int m = 0; m < grounds.Count; m++)
			{
				groups[groundNames.IndexOf(GenerateGroundName(grounds[m], depths[m]))].Add(grounds[m]);
			}
			return groups;
		}

		private string GenerateGroundName(GameObject go, int depth)
		{
			if (depth >= 0)
			{
				return string.Format("{0}_{1}", go.name, depth);
			}
			return go.name;
		}

		private List<List<GameObject>> FindProps()
		{
			List<GameObject> props = new List<GameObject>(GameObject.FindGameObjectsWithTag("Prop"));
			List<List<GameObject>> groups = new List<List<GameObject>>();
			if (props.Count == 0)
			{
				return groups;
			}
			List<bool> groupUsed = new List<bool>();
			for (int i = 0; i < props.Count; i++)
			{
				groupUsed.Add(false);
			}
			for (int j = 0; j < groundDepths.Count; j++)
			{
				List<GameObject> propGroup = new List<GameObject>();
				for (int k = 0; k < props.Count; k++)
				{
					int depth = (int)(props[k].transform.position.z * DepthUnitsPerWorldUnit);
					if (!groupUsed[k] && depth < groundDepths[j])
					{
						int insertIndex = -1;
						for (int l = 0; l < propGroup.Count; l++)
						{
							int otherDepth = (int)(propGroup[l].transform.position.z * DepthUnitsPerWorldUnit);
							if (otherDepth < depth)
							{
								insertIndex = l;
								break;
							}
						}
						if (insertIndex >= 0)
						{
							propGroup.Insert(insertIndex, props[k]);
						}
						else
						{
							propGroup.Add(props[k]);
						}
						groupUsed[k] = true;
					}
				}
				if (propGroup.Count > 0)
				{
					groups.Add(propGroup);
				}
			}
			return groups;
		}

		private IEnumerator DelayedAction(Action action)
		{
			yield return null;
			if (action != null)
			{
				action();
			}
			yield break;
		}

		private List<int> groundDepths;
	}
}
