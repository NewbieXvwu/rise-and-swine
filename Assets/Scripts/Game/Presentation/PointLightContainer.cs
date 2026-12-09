using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace RiseAndSwine.Presentation
{
	public class PointLightContainer : MonoBehaviour
	{
		private void Awake()
		{
			if (PointLightContainer.instance == null)
			{
				PointLightContainer.instance = this;
				return;
			}
			Destroy(gameObject);
		}

		private void Start()
		{
			root = transform;
			UpdateMeshes();
		}

		private void Update()
		{
			for (int i = 0; i < lights.Count; i++)
			{
				if (lights[i].lightSource != null)
				{
					lights[i].transform.position = new Vector3(lights[i].lightSource.position.x, lights[i].lightSource.position.y, lights[i].transform.position.z);
					lights[i].transform.rotation = Quaternion.AngleAxis(lights[i].lightSource.rotation.eulerAngles.z, Vector3.forward);
				}
				lights[i].border.transform.position = lights[i].transform.position + Vector3.forward * 0.5f;
				lights[i].border.transform.rotation = Quaternion.AngleAxis(lights[i].transform.rotation.eulerAngles.z, Vector3.forward);
				if (lights[i].lightType == PointLightMask.LightType.PointLight)
				{
					Vector3 localScale = lights[i].transform.localScale;
					lights[i].border.transform.localScale = new Vector3(localScale.x + lights[i].borderWidth, localScale.y + lights[i].borderWidth, 1f);
				}
				else
				{
					lights[i].border.transform.localScale = lights[i].transform.localScale;
				}
			}
		}

		public void UpdateMeshes()
		{
			if (lightContainer == null)
			{
				lightContainer = new GameObject("LightMeshes");
				lightContainer.transform.parent = root;
				lightContainer.transform.localPosition = Vector3.zero;
				lightContainer.transform.localScale = Vector3.one;
				lightContainer.transform.localRotation = Quaternion.identity;
			}
			if (lightContainer.transform.childCount > 0)
			{
				for (int i = 0; i < lightContainer.transform.childCount; i++)
				{
					Destroy(lightContainer.transform.GetChild(i).gameObject);
				}
			}
			lights = new List<PointLightMask>();
			lightSources = new List<PointLightSource>();
			foreach (PointLightSource item in FindObjectsByType<PointLightSource>())
			{
				lightSources.Add(item);
			}
			SortInCreationOrder(lightSources);
			for (int k = 0; k < lightSources.Count; k++)
			{
				PointLightSource lightSource = lightSources[k];
				CreateLight(k, lightSource);
			}
			if (lightSkinMesh == null)
			{
				lightSkinMesh = new GameObject("LightSkinnedMesh");
				lightSkinMesh.transform.parent = root;
				lightSkinMesh.transform.localPosition = Vector3.zero;
				lightSkinMesh.transform.localRotation = Quaternion.identity;
				lightSmr = lightSkinMesh.AddComponent<SkinnedMeshRenderer>();
				lightSmr.updateWhenOffscreen = true;
			}
			CollectMeshes();
		}

		private void CreateLight(int id, PointLightSource _lightSource)
		{
			Transform transform = lightContainer.transform;
			GameObject gameObject;
			if (_lightSource.lightType == PointLightMask.LightType.PointLight)
			{
				gameObject = Instantiate<GameObject>(pointLightPrefab);
				gameObject.name = string.Format("PointLight{0:00}", id);
			}
			else
			{
				gameObject = Instantiate<GameObject>(beamLightPrefab);
				gameObject.name = string.Format("BeamLight{0:00}", id);
			}
			gameObject.transform.parent = transform;
			gameObject.transform.localPosition = Vector3.zero;
			gameObject.transform.localScale = Vector3.one;
			gameObject.transform.localRotation = Quaternion.identity;
			PointLightMask component = gameObject.GetComponent<PointLightMask>();
			component.border = Instantiate<GameObject>(borderPrefab);
			component.border.transform.parent = transform;
			component.border.transform.localPosition = new Vector3(0f, 0f, 0.1f);
			component.border.transform.localScale = Vector3.one;
			component.border.transform.localRotation = Quaternion.identity;
			component.border.name = string.Format("Border{0:00}", id);
			component.radius = _lightSource.size;
			component.borderWidth = _lightSource.borderWidth;
			component.lightSource = _lightSource.transform;
			component.vertexCount = _lightSource.vertexCount;
			_lightSource.lightTransform = component.transform;
			component.lightType = _lightSource.lightType;
			if (component.lightType == PointLightMask.LightType.BeamLight)
			{
				BeamLightMask beamLightMask = component as BeamLightMask;
				beamLightMask.angle = _lightSource.beamAngle;
				beamLightMask.cutHeight = _lightSource.beamCut;
				GameObject baseLightObject = Instantiate<GameObject>(pointLightPrefab);
				baseLightObject.name = string.Format("BeamLightBase{0:00}", id);
				baseLightObject.transform.parent = transform;
				baseLightObject.transform.localPosition = Vector3.zero;
				baseLightObject.transform.localScale = Vector3.one;
				baseLightObject.transform.localRotation = Quaternion.identity;
				PointLightMask baseLight = baseLightObject.GetComponent<PointLightMask>();
				baseLight.border = Instantiate<GameObject>(borderPrefab);
				baseLight.border.transform.parent = transform;
				baseLight.border.transform.localPosition = new Vector3(0f, 0f, 0.1f);
				baseLight.border.transform.localScale = Vector3.one;
				baseLight.border.transform.localRotation = Quaternion.identity;
				baseLight.border.name = string.Format("Border{0:00}", id);
				baseLight.radius = 0.5f;
				baseLight.borderWidth = 0.5f;
				baseLight.lightSource = _lightSource.transform;
				baseLight.vertexCount = _lightSource.vertexCount;
				_lightSource.baseLightTransform = baseLight.transform;
				baseLight.lightType = PointLightMask.LightType.PointLight;
				baseLight.UpdateMesh();
				_lightSource.colliderSize = baseLight.radius + baseLight.borderWidth;
				lights.Add(baseLight);
			}
			component.UpdateMesh();
			if (component.lightType == PointLightMask.LightType.BeamLight)
			{
				BeamLightMask beamLightMask2 = (BeamLightMask)component;
				_lightSource.colliderSize = beamLightMask2.colliderSize;
				_lightSource.beamArcCenter = beamLightMask2.arcCenter;
			}
			else
			{
				_lightSource.colliderSize = _lightSource.size + _lightSource.borderWidth;
			}
			lights.Add(component);
		}

		public void CollectMeshes()
		{
			int count = lights.Count;
			Transform[] array = new Transform[count * 2];
			List<BoneWeight> list = new List<BoneWeight>();
			List<Matrix4x4> bindPoses = new List<Matrix4x4>();
			List<Vector3> vertices = new List<Vector3>();
			List<int> lightTriangles = new List<int>();
			List<int> borderTriangles = new List<int>();
			List<Vector2> uvs = new List<Vector2>();
			int vertexOffset = 0;
			int lightIndex = 0;
			for (int i = 0; i < count; i++)
			{
				PointLightMask pointLightMask = lights[i];
				MeshFilter meshFilter = pointLightMask.meshFilter;
				Transform transform = pointLightMask.transform;
				array[lightIndex] = transform;
				bindPoses.Add(array[lightIndex].worldToLocalMatrix * root.localToWorldMatrix);
				for (int j = 0; j < meshFilter.sharedMesh.vertexCount; j++)
				{
					vertices.Add(transform.localPosition + meshFilter.sharedMesh.vertices[j]);
					uvs.Add(meshFilter.sharedMesh.uv[j]);
					list.Add(new BoneWeight
					{
						boneIndex0 = lightIndex,
						weight0 = 1f
					});
				}
				for (int k = 0; k < meshFilter.sharedMesh.triangles.Length; k++)
				{
					lightTriangles.Add(vertexOffset + meshFilter.sharedMesh.triangles[k]);
				}
				vertexOffset += meshFilter.sharedMesh.vertexCount;
				lightIndex++;
			}
			for (int l = 0; l < count; l++)
			{
				PointLightMask pointLightMask2 = lights[l];
				if (!(pointLightMask2.border == null))
				{
					MeshFilter component = pointLightMask2.border.GetComponent<MeshFilter>();
					Transform borderTransform = pointLightMask2.border.transform;
					array[lightIndex] = borderTransform;
					bindPoses.Add(array[lightIndex].worldToLocalMatrix * root.localToWorldMatrix);
					for (int m = 0; m < component.sharedMesh.vertexCount; m++)
					{
						vertices.Add(borderTransform.localPosition + component.sharedMesh.vertices[m]);
						uvs.Add(component.sharedMesh.uv[m]);
						list.Add(new BoneWeight
						{
							boneIndex0 = lightIndex,
							weight0 = 1f
						});
					}
					for (int n = 0; n < component.sharedMesh.triangles.Length; n++)
					{
						borderTriangles.Add(vertexOffset + component.sharedMesh.triangles[n]);
					}
					vertexOffset += component.sharedMesh.vertexCount;
					lightIndex++;
				}
			}
			Mesh mesh = new Mesh();
			mesh.name = "LightCompoundMesh";
			mesh.vertices = vertices.ToArray();
			mesh.subMeshCount = 2;
			mesh.SetTriangles(lightTriangles.ToArray(), 0);
			mesh.SetTriangles(borderTriangles.ToArray(), 1);
			mesh.uv = uvs.ToArray();
			mesh.boneWeights = list.ToArray();
			mesh.bindposes = bindPoses.ToArray();
			mesh.RecalculateNormals();
			mesh.RecalculateBounds();
			Material[] sharedMaterials = new Material[]
			{
				lightMaterial,
				borderMaterial
			};
			lightSmr.sharedMaterials = sharedMaterials;
			lightSmr.bones = array;
			lightSmr.sharedMesh = mesh;
			lightSmr.shadowCastingMode = ShadowCastingMode.Off;
			lightSmr.receiveShadows = false;
			foreach (PointLightSource pointLightSource in lightSources)
			{
				if (pointLightSource.lightType == PointLightMask.LightType.PointLight)
				{
					pointLightSource.lightTransform.localScale = new Vector3(pointLightSource.size, pointLightSource.size, 1f);
				}
				else
				{
					pointLightSource.baseLightTransform.localScale = new Vector3(0.5f, 0.5f, 1f);
				}
				pointLightSource.Init();
			}
		}

		// Puts the pool in the original game's order: newest light first.
		//
		// The pool's order is the order of the combined mesh and of the
		// PointLightNN and BorderNN objects, and Init gives each light its
		// trigger in it. Unity 6.7's FindObjectsByType returns objects in an
		// order that depends on what the process allocated before. The original
		// game (Unity 2017.4) sorted the result by ascending signed instance ID,
		// and objects created at run time got decreasing IDs, so it built every
		// pool newest light first; the retail Android player did so in all 48
		// sampled pools (docs/research/retail-light-order.md). The query and
		// what it finds stay as they were; only the result is sorted.
		//
		// A light made while the level loaded sorts by its record, descending,
		// so the loader's lights come by descending record and a light that a
		// record's own code made (StartPointLight, made in LevelManager's
		// OnDataLoaded) comes where that record's lights would. Lights made
		// after the level loaded are the newest. Within a record, and after the
		// load, the light made last comes first.
		internal static void SortInCreationOrder(List<PointLightSource> pool)
		{
			pool.Sort(s_creationOrder);
		}

		private static readonly Comparison<PointLightSource> s_creationOrder = CompareCreationOrder;

		internal static int CompareCreationOrder(PointLightSource a, PointLightSource b) =>
			CreationKey.CompareDescending(((ICreationOrdered)a).CreationKey, ((ICreationOrdered)b).CreationKey);

		// The lights of the pool, in its order; null until it is first built.
		internal IReadOnlyList<PointLightSource> LightSources => lightSources;

		public Material lightMaterial;

		public Material borderMaterial;

		public GameObject pointLightPrefab;

		public GameObject beamLightPrefab;

		public GameObject borderPrefab;

		private GameObject lightContainer;

		private GameObject lightSkinMesh;

		private Transform root;

		private SkinnedMeshRenderer lightSmr;

		private List<PointLightMask> lights;

		private List<PointLightSource> lightSources;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			PointLightContainer.instance = null;
		}

		private static PointLightContainer instance;
	}
}
