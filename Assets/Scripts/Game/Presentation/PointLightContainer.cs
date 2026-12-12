using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class PointLightContainer : MonoBehaviour
	{
		private void Awake()
		{
			if (PointLightContainer.s_instance == null)
			{
				PointLightContainer.s_instance = this;
				return;
			}
			Destroy(gameObject);
		}

		private void Start()
		{
			m_root = transform;
			UpdateMeshes();
		}

		private void Update()
		{
			for (int i = 0; i < m_lights.Count; i++)
			{
				if (m_lights[i].LightSource != null)
				{
					m_lights[i].transform.position = new Vector3(m_lights[i].LightSource.position.x, m_lights[i].LightSource.position.y, m_lights[i].transform.position.z);
					m_lights[i].transform.rotation = Quaternion.AngleAxis(m_lights[i].LightSource.rotation.eulerAngles.z, Vector3.forward);
				}
				m_lights[i].Border.transform.position = m_lights[i].transform.position + Vector3.forward * 0.5f;
				m_lights[i].Border.transform.rotation = Quaternion.AngleAxis(m_lights[i].transform.rotation.eulerAngles.z, Vector3.forward);
				if (m_lights[i].LightKind == PointLightMask.LightType.PointLight)
				{
					Vector3 localScale = m_lights[i].transform.localScale;
					m_lights[i].Border.transform.localScale = new Vector3(localScale.x + m_lights[i].BorderWidth, localScale.y + m_lights[i].BorderWidth, 1f);
				}
				else
				{
					m_lights[i].Border.transform.localScale = m_lights[i].transform.localScale;
				}
			}
		}

		public void UpdateMeshes()
		{
			if (m_lightContainer == null)
			{
				m_lightContainer = new GameObject("LightMeshes");
				m_lightContainer.transform.parent = m_root;
				m_lightContainer.transform.localPosition = Vector3.zero;
				m_lightContainer.transform.localScale = Vector3.one;
				m_lightContainer.transform.localRotation = Quaternion.identity;
			}
			if (m_lightContainer.transform.childCount > 0)
			{
				for (int i = 0; i < m_lightContainer.transform.childCount; i++)
				{
					Destroy(m_lightContainer.transform.GetChild(i).gameObject);
				}
			}
			m_lights = new List<PointLightMask>();
			m_lightSources = new List<PointLightSource>();
			foreach (PointLightSource item in FindObjectsByType<PointLightSource>())
			{
				m_lightSources.Add(item);
			}
			SortInCreationOrder(m_lightSources);
			for (int k = 0; k < m_lightSources.Count; k++)
			{
				PointLightSource lightSource = m_lightSources[k];
				CreateLight(k, lightSource);
			}
			if (m_lightSkinMesh == null)
			{
				m_lightSkinMesh = new GameObject("LightSkinnedMesh");
				m_lightSkinMesh.transform.parent = m_root;
				m_lightSkinMesh.transform.localPosition = Vector3.zero;
				m_lightSkinMesh.transform.localRotation = Quaternion.identity;
				m_lightRenderer = m_lightSkinMesh.AddComponent<SkinnedMeshRenderer>();
				m_lightRenderer.updateWhenOffscreen = true;
			}
			CollectMeshes();
		}

		private void CreateLight(int id, PointLightSource _lightSource)
		{
			Transform transform = m_lightContainer.transform;
			GameObject gameObject;
			if (_lightSource.LightType == PointLightMask.LightType.PointLight)
			{
				gameObject = Instantiate<GameObject>(m_pointLightPrefab);
				gameObject.name = string.Format("PointLight{0:00}", id);
			}
			else
			{
				gameObject = Instantiate<GameObject>(m_beamLightPrefab);
				gameObject.name = string.Format("BeamLight{0:00}", id);
			}
			gameObject.transform.parent = transform;
			gameObject.transform.localPosition = Vector3.zero;
			gameObject.transform.localScale = Vector3.one;
			gameObject.transform.localRotation = Quaternion.identity;
			PointLightMask component = gameObject.GetComponent<PointLightMask>();
			component.Border = Instantiate<GameObject>(m_borderPrefab);
			component.Border.transform.parent = transform;
			component.Border.transform.localPosition = new Vector3(0f, 0f, 0.1f);
			component.Border.transform.localScale = Vector3.one;
			component.Border.transform.localRotation = Quaternion.identity;
			component.Border.name = string.Format("Border{0:00}", id);
			component.Radius = _lightSource.Size;
			component.BorderWidth = _lightSource.BorderWidth;
			component.LightSource = _lightSource.transform;
			component.VertexCount = _lightSource.VertexCount;
			_lightSource.LightTransform = component.transform;
			component.LightKind = _lightSource.LightType;
			if (component.LightKind == PointLightMask.LightType.BeamLight)
			{
				BeamLightMask beamLightMask = component as BeamLightMask;
				beamLightMask.Angle = _lightSource.BeamAngle;
				beamLightMask.CutHeight = _lightSource.BeamCut;
				GameObject baseLightObject = Instantiate<GameObject>(m_pointLightPrefab);
				baseLightObject.name = string.Format("BeamLightBase{0:00}", id);
				baseLightObject.transform.parent = transform;
				baseLightObject.transform.localPosition = Vector3.zero;
				baseLightObject.transform.localScale = Vector3.one;
				baseLightObject.transform.localRotation = Quaternion.identity;
				PointLightMask baseLight = baseLightObject.GetComponent<PointLightMask>();
				baseLight.Border = Instantiate<GameObject>(m_borderPrefab);
				baseLight.Border.transform.parent = transform;
				baseLight.Border.transform.localPosition = new Vector3(0f, 0f, 0.1f);
				baseLight.Border.transform.localScale = Vector3.one;
				baseLight.Border.transform.localRotation = Quaternion.identity;
				baseLight.Border.name = string.Format("Border{0:00}", id);
				baseLight.Radius = 0.5f;
				baseLight.BorderWidth = 0.5f;
				baseLight.LightSource = _lightSource.transform;
				baseLight.VertexCount = _lightSource.VertexCount;
				_lightSource.BaseLightTransform = baseLight.transform;
				baseLight.LightKind = PointLightMask.LightType.PointLight;
				baseLight.UpdateMesh();
				_lightSource.ColliderSize = baseLight.Radius + baseLight.BorderWidth;
				m_lights.Add(baseLight);
			}
			component.UpdateMesh();
			if (component.LightKind == PointLightMask.LightType.BeamLight)
			{
				BeamLightMask beamLightMask2 = (BeamLightMask)component;
				_lightSource.ColliderSize = beamLightMask2.ColliderSize;
				_lightSource.BeamArcCenter = beamLightMask2.ArcCenter;
			}
			else
			{
				_lightSource.ColliderSize = _lightSource.Size + _lightSource.BorderWidth;
			}
			m_lights.Add(component);
		}

		public void CollectMeshes()
		{
			int count = m_lights.Count;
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
				PointLightMask pointLightMask = m_lights[i];
				MeshFilter meshFilter = pointLightMask.MeshFilter;
				Transform transform = pointLightMask.transform;
				array[lightIndex] = transform;
				bindPoses.Add(array[lightIndex].worldToLocalMatrix * m_root.localToWorldMatrix);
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
				PointLightMask pointLightMask2 = m_lights[l];
				if (!(pointLightMask2.Border == null))
				{
					MeshFilter component = pointLightMask2.Border.GetComponent<MeshFilter>();
					Transform borderTransform = pointLightMask2.Border.transform;
					array[lightIndex] = borderTransform;
					bindPoses.Add(array[lightIndex].worldToLocalMatrix * m_root.localToWorldMatrix);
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
				m_lightMaterial,
				m_borderMaterial
			};
			m_lightRenderer.sharedMaterials = sharedMaterials;
			m_lightRenderer.bones = array;
			m_lightRenderer.sharedMesh = mesh;
			m_lightRenderer.shadowCastingMode = ShadowCastingMode.Off;
			m_lightRenderer.receiveShadows = false;
			foreach (PointLightSource pointLightSource in m_lightSources)
			{
				if (pointLightSource.LightType == PointLightMask.LightType.PointLight)
				{
					pointLightSource.LightTransform.localScale = new Vector3(pointLightSource.Size, pointLightSource.Size, 1f);
				}
				else
				{
					pointLightSource.BaseLightTransform.localScale = new Vector3(0.5f, 0.5f, 1f);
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
		internal IReadOnlyList<PointLightSource> LightSources => m_lightSources;

		// LightManager swaps it when night vision turns on or off.
		public Material BorderMaterial
		{
			get => m_borderMaterial;
			set => m_borderMaterial = value;
		}

		[FormerlySerializedAs("lightMaterial")]
		[SerializeField]
		private Material m_lightMaterial;

		[FormerlySerializedAs("borderMaterial")]
		[SerializeField]
		private Material m_borderMaterial;

		[FormerlySerializedAs("pointLightPrefab")]
		[SerializeField]
		private GameObject m_pointLightPrefab;

		[FormerlySerializedAs("beamLightPrefab")]
		[SerializeField]
		private GameObject m_beamLightPrefab;

		[FormerlySerializedAs("borderPrefab")]
		[SerializeField]
		private GameObject m_borderPrefab;

		private GameObject m_lightContainer;

		private GameObject m_lightSkinMesh;

		private Transform m_root;

		private SkinnedMeshRenderer m_lightRenderer;

		private List<PointLightMask> m_lights;

		private List<PointLightSource> m_lightSources;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			PointLightContainer.s_instance = null;
		}

		private static PointLightContainer s_instance;
	}
}
