using System.Collections.Generic;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class MenuContraptionController : MonoBehaviour
	{
		public void StartRemoveTimer(float time)
		{
			m_removeTimerStarted = true;
			m_removeTime = time;
		}

		public Contraption CreateContraption(TextAsset contraptionData)
		{
			m_contraptionData = contraptionData;
			Vector2 v = base.transform.position;
			v.x = -5f + -15f * (float)Screen.width / (float)Screen.height;
			base.transform.position = v;
			Transform transform = Instantiate<Transform>(m_gameData.m_contraptionPrefab, base.transform.position, Quaternion.identity);
			transform.parent = base.transform;
			m_contraption = transform.GetComponent<Contraption>();
			ContraptionDataset cds = WPFPrefs.LoadContraptionDataset(m_contraptionData);
			BuildContraption(cds);
			m_contraption.StartContraption();
			m_contraption.ActivateAllPoweredParts();
			return m_contraption;
		}

		private void Update()
		{
			if (m_removeTimerStarted)
			{
				m_timer += Time.deltaTime;
				if (m_timer > m_removeTime)
				{
					m_removeTimerStarted = false;
					m_removePhase = true;
					m_timer = 0f;
					m_contraption.DestroyAllJoints();
					m_contraption.ActivateParts((BasePart part) => BasePart.BaseType(part.m_partType) == BasePart.PartType.Balloon || BasePart.BaseType(part.m_partType) == BasePart.PartType.Sandbag);
					m_partsToRemove = new Queue<BasePart>(m_contraption.Parts);
				}
			}
			else if (m_removePhase)
			{
				if (m_partsToRemove.Count > 0)
				{
					m_timer += Time.deltaTime;
					if (m_timer > 0.05f)
					{
						m_timer -= 0.05f;
						BasePart basePart = m_partsToRemove.Dequeue();
						if (basePart)
						{
							WPFMonoBehaviour.effectManager.CreateParticles(m_gameData.m_dustParticles.GetComponent<ParticleSystem>(), basePart.transform.position, false);
							basePart.transform.position += 1000f * Vector3.right;
						}
					}
				}
				else
				{
					Destroy(gameObject);
					Destroy(m_contraption.gameObject);
				}
			}
		}

		private void BuildContraption(ContraptionDataset cds)
		{
			Dictionary<BasePart.PartType, int> dictionary = new Dictionary<BasePart.PartType, int>();
			foreach (ContraptionDataset.ContraptionDatasetUnit contraptionDatasetUnit in cds.ContraptionDatasetList)
			{
				BasePart.PartType partType = (BasePart.PartType)contraptionDatasetUnit.partType;
				List<BasePart> list = new List<BasePart>(m_gameData.GetCustomPart(partType).PartList);
				for (int i = 0; i < list.Count; i++)
				{
					if (!list[i].craftable && !list[i].lootCrateReward)
					{
						list.RemoveAt(i--);
					}
				}
				BasePart basePart;
				if (dictionary.ContainsKey(partType))
				{
					basePart = ((dictionary[partType] != -1) ? list[dictionary[partType]] : m_gameData.GetPart(partType).GetComponent<BasePart>());
				}
				else if (UnityEngine.Random.Range(0, 100) > 50 && list.Count > 0)
				{
					int num = UnityEngine.Random.Range(0, list.Count);
					basePart = list[num];
					dictionary.Add(partType, num);
				}
				else
				{
					basePart = m_gameData.GetPart(partType).GetComponent<BasePart>();
					dictionary.Add(partType, -1);
				}
				if (contraptionDatasetUnit == null)
				{
				}
				if (basePart == null)
				{
				}
				BuildPart(contraptionDatasetUnit, basePart);
			}
		}

		private BasePart BuildPart(ContraptionDataset.ContraptionDatasetUnit cdu, BasePart partPrefab)
		{
			BasePart basePart = InstantiatePart(cdu.x, cdu.y, partPrefab);
			if (cdu.flipped)
			{
				basePart.SetFlipped(true);
			}
			else
			{
				basePart.SetRotation((BasePart.GridRotation)cdu.rot);
			}
			return basePart;
		}

		private BasePart InstantiatePart(int coordX, int coordY, BasePart partPrefab)
		{
			GameObject gameObject = Instantiate<GameObject>(partPrefab.gameObject);
			BasePart component = gameObject.GetComponent<BasePart>();
			component.PrePlaced();
			m_contraption.SetPartAt(coordX, coordY, component);
			return component;
		}

		public GameData m_gameData;

		private TextAsset m_contraptionData;

		private Contraption m_contraption;

		private float m_timer;

		private bool m_removeTimerStarted;

		private float m_removeTime;

		private bool m_removePhase;

		private Queue<BasePart> m_partsToRemove = new Queue<BasePart>();
	}
}
