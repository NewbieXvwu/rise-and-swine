using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class AtlasMaterials : MonoBehaviour
	{
		public static AtlasMaterials Instance
		{
			get
			{
				if (AtlasMaterials.s_instance == null)
				{
					GameObject gameObject = Resources.Load<GameObject>("Utility/AtlasMaterials");
					if (gameObject != null)
					{
						GameObject instanceObject = Instantiate<GameObject>(gameObject);
						DontDestroyOnLoad(instanceObject);
						AtlasMaterials.s_instance = instanceObject.GetComponent<AtlasMaterials>();
					}
					else
					{
						Debug.LogError("AtlasMaterials: no prefab at Resources/Utility/AtlasMaterials");
					}
				}
				return AtlasMaterials.s_instance;
			}
		}

		public static bool IsInstantiated
		{
			get
			{
				return AtlasMaterials.s_instance != null;
			}
		}

		public List<Material> NormalMaterials
		{
			get
			{
				return normalMaterials;
			}
		}

		public List<Material> DimmedRenderQueueMaterials
		{
			get
			{
				return dimmedRenderQueueMaterials;
			}
		}

		public List<Material> RenderQueueMaterials
		{
			get
			{
				return renderQueueMaterials;
			}
		}

		public List<Material> PartQueueZMaterials
		{
			get
			{
				return partQueueZMaterials;
			}
		}

		public List<Material> GrayMaterials
		{
			get
			{
				return grayMaterials;
			}
		}

		public List<Material> ShineMaterials
		{
			get
			{
				return shineMaterials;
			}
		}

		public List<Material> AlphaMaterials
		{
			get
			{
				return alphaMaterials;
			}
		}

		public Material GetMaterial(Material source, MaterialType materialType)
		{
			if (source == null)
			{
				return null;
			}
			int materialIndex = -1;
			for (int i = normalMaterials.Count - 1; i >= 0; i--)
			{
				if (source.name.StartsWith(normalMaterials[i].name))
				{
					materialIndex = i;
					break;
				}
			}
			if (materialIndex < 0)
			{
				return null;
			}
			switch (materialType)
			{
				case AtlasMaterials.MaterialType.Normal:
					if (materialIndex < normalMaterials.Count)
					{
						return normalMaterials[materialIndex];
					}
					break;
				case AtlasMaterials.MaterialType.Dimmed:
					if (materialIndex < dimmedRenderQueueMaterials.Count)
					{
						return dimmedRenderQueueMaterials[materialIndex];
					}
					break;
				case AtlasMaterials.MaterialType.PartRender:
					if (materialIndex < renderQueueMaterials.Count)
					{
						return renderQueueMaterials[materialIndex];
					}
					break;
				case AtlasMaterials.MaterialType.PartZ:
					if (materialIndex < partQueueZMaterials.Count)
					{
						return partQueueZMaterials[materialIndex];
					}
					break;
				case AtlasMaterials.MaterialType.Gray:
					if (materialIndex < grayMaterials.Count)
					{
						return grayMaterials[materialIndex];
					}
					break;
				case AtlasMaterials.MaterialType.Shiny:
					if (materialIndex < shineMaterials.Count)
					{
						return shineMaterials[materialIndex];
					}
					break;
				case AtlasMaterials.MaterialType.Alpha:
					if (materialIndex < alphaMaterials.Count)
					{
						return alphaMaterials[materialIndex];
					}
					break;
			}
			return null;
		}

		public Material GetCachedMaterialInstance(Material source, MaterialType materialType)
		{
			if (source == null)
			{
				return null;
			}
			if (cachedMaterialInstances == null)
			{
				cachedMaterialInstances = new Dictionary<string, Material>();
			}
			string materialKey = GetMaterialKey(source, materialType);
			Material material;
			if (cachedMaterialInstances.TryGetValue(materialKey, out material))
			{
				return material;
			}
			Material material2 = GetMaterial(source, materialType);
			if (material2 == null)
			{
				return null;
			}
			material = new Material(material2);
			cachedMaterialInstances.Add(materialKey, material);
			AddMaterialInstance(material);
			return material;
		}

		private string GetMaterialKey(Material source, MaterialType materialType)
		{
			if (source.name.Contains("_"))
			{
				return string.Format("{0}_{1}", source.name.Split(new char[]
				{
					'_'
				})[0], materialType.ToString());
			}
			else
			{
				return string.Format("{0}_{1}", source.name, materialType.ToString());
			}
		}

		public void AddMaterialInstance(Material materialInstance)
		{
			if (materialInstance == null)
			{
				return;
			}
			if (materialInstances == null)
			{
				materialInstances = new Dictionary<int, List<Material>>();
			}
			int indexForMaterial = GetIndexForMaterial(materialInstance);
			if (indexForMaterial >= 0 && indexForMaterial < atlasMaterialReferencePaths.Count)
			{
				List<Material> list;
				if (materialInstances.TryGetValue(indexForMaterial, out list))
				{
					list.Add(materialInstance);
				}
				else
				{
					list = new List<Material>();
					list.Add(materialInstance);
					materialInstances.Add(indexForMaterial, list);
				}
			}
		}

		public void RemoveMaterialInstance(Material materialInstance)
		{
			if (materialInstance == null)
			{
				return;
			}
			if (materialInstances == null)
			{
				materialInstances = new Dictionary<int, List<Material>>();
			}
			int indexForMaterial = GetIndexForMaterial(materialInstance);
			List<Material> list;
			// An atlas none of whose materials were instanced has nothing to remove.
			if (indexForMaterial >= 0 && indexForMaterial < atlasMaterialReferencePaths.Count && materialInstances.TryGetValue(indexForMaterial, out list))
			{
				list.Remove(materialInstance);
			}
		}

		private int GetIndexForMaterial(Material source)
		{
			if (source != null)
			{
				for (int i = normalMaterials.Count - 1; i >= 0; i--)
				{
					if (source.mainTexture.name.StartsWith(normalMaterials[i].name))
					{
						return i;
					}
				}
			}
			return -1;
		}

		private void OnApplicationPause(bool paused)
		{
			// Mobile only: on desktop, with Run In Background off, OnApplicationPause
			// fires on every focus loss (Cmd+Tab), and dropping and reloading all the
			// atlases behind a loading screen each time is a long stall for nothing.
			if (DeviceInfo.IsDesktop)
			{
				return;
			}
			ReleaseTextureMemory(paused);
		}

		private void ReleaseTextureMemory(bool release)
		{
			SetEmptyAtlases(release);
			if (loadingScreen != null && WPFMonoBehaviour.hudCamera != null)
			{
				loadingScreen.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward;
				loadingScreen.SetActive(release);
			}
			Resources.UnloadUnusedAssets();
			GC.Collect();
		}

		private void SetEmptyAtlases(bool setEmpty)
		{
			for (int i = 0; i < atlasMaterialReferencePaths.Count; i++)
			{
				Texture mainTexture = emptyTexture;
				if (!setEmpty && atlasMaterialReferencePaths[i] != null)
				{
					Material material = Resources.Load<Material>(atlasMaterialReferencePaths[i]);
					if (material != null)
					{
						mainTexture = material.mainTexture;
					}
					else
					{
						Debug.LogError("AtlasMaterials: no atlas material at Resources/" + atlasMaterialReferencePaths[i]);
					}
				}
				if (i < normalMaterials.Count)
				{
					normalMaterials[i].mainTexture = mainTexture;
				}
				if (i < dimmedRenderQueueMaterials.Count)
				{
					dimmedRenderQueueMaterials[i].mainTexture = mainTexture;
				}
				if (i < renderQueueMaterials.Count)
				{
					renderQueueMaterials[i].mainTexture = mainTexture;
				}
				if (i < partQueueZMaterials.Count)
				{
					partQueueZMaterials[i].mainTexture = mainTexture;
				}
				if (i < grayMaterials.Count)
				{
					grayMaterials[i].mainTexture = mainTexture;
				}
				if (i < shineMaterials.Count)
				{
					shineMaterials[i].mainTexture = mainTexture;
				}
				if (i < alphaMaterials.Count)
				{
					alphaMaterials[i].mainTexture = mainTexture;
				}
				if (materialInstances != null)
				{
					List<Material> list;
					// Only atlases with instanced materials have a list to update.
					if (materialInstances.TryGetValue(i, out list) && list != null)
					{
						for (int j = 0; j < list.Count; j++)
						{
							list[j].mainTexture = mainTexture;
						}
					}
				}
			}
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			AtlasMaterials.s_instance = null;
		}

		private static AtlasMaterials s_instance;

		[SerializeField]
		private Texture2D emptyTexture;

		[SerializeField]
		private GameObject loadingScreen;

		[SerializeField]
		private List<Material> normalMaterials;

		[SerializeField]
		private List<Material> dimmedRenderQueueMaterials;

		[SerializeField]
		private List<Material> renderQueueMaterials;

		[SerializeField]
		private List<Material> partQueueZMaterials;

		[SerializeField]
		private List<Material> grayMaterials;

		[SerializeField]
		private List<Material> shineMaterials;

		[SerializeField]
		private List<Material> alphaMaterials;

		private Dictionary<string, Material> cachedMaterialInstances;

		private Dictionary<int, List<Material>> materialInstances;

		private Dictionary<int, string> atlasMaterialReferencePaths = new Dictionary<int, string>
		{
			{
				0,
				"GUISystem/RefIngameAtlas"
			},
			{
				1,
				"GUISystem/RefIngameAtlas2"
			},
			{
				2,
				"GUISystem/RefIngameAtlas3"
			},
			{
				3,
				"GUISystem/RefMenuAtlas"
			},
			{
				4,
				"GUISystem/RefMenuAtlas2"
			}
		};

		public enum MaterialType
		{
			Normal,
			Dimmed,
			PartRender,
			PartZ,
			Gray,
			Shiny,
			Alpha
		}
	}
}
