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
			Vector2 contraptionPosition = base.transform.position;
			contraptionPosition.x = -5f + -15f * (float)Screen.width / (float)Screen.height;
			base.transform.position = contraptionPosition;
			Transform contraptionTransform = Instantiate<Transform>(m_gameData.m_contraptionPrefab, base.transform.position, Quaternion.identity);
			contraptionTransform.parent = base.transform;
			m_contraption = contraptionTransform.GetComponent<Contraption>();
			ContraptionDataset dataset = WPFPrefs.LoadContraptionDataset(m_contraptionData);
			BuildContraption(dataset);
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
			Dictionary<BasePart.PartType, int> partIndices = new Dictionary<BasePart.PartType, int>();
			foreach (ContraptionDataset.ContraptionDatasetUnit datasetUnit in cds.ContraptionDatasetList)
			{
				BasePart.PartType partType = (BasePart.PartType)datasetUnit.partType;
				List<BasePart> partCandidates = new List<BasePart>(m_gameData.GetCustomPart(partType).PartList);
				for (int partIndex = 0; partIndex < partCandidates.Count; partIndex++)
				{
					if (!partCandidates[partIndex].craftable && !partCandidates[partIndex].lootCrateReward)
					{
						partCandidates.RemoveAt(partIndex--);
					}
				}
				BasePart selectedPart;
				if (partIndices.ContainsKey(partType))
				{
					selectedPart = ((partIndices[partType] != -1) ? partCandidates[partIndices[partType]] : m_gameData.GetPart(partType).GetComponent<BasePart>());
				}
				else if (UnityEngine.Random.Range(0, 100) > 50 && partCandidates.Count > 0)
				{
					int randomIndex = UnityEngine.Random.Range(0, partCandidates.Count);
					selectedPart = partCandidates[randomIndex];
					partIndices.Add(partType, randomIndex);
				}
				else
				{
					selectedPart = m_gameData.GetPart(partType).GetComponent<BasePart>();
					partIndices.Add(partType, -1);
				}
				if (datasetUnit == null)
				{
				}
				if (selectedPart == null)
				{
				}
				BuildPart(datasetUnit, selectedPart);
			}
		}

		private BasePart BuildPart(ContraptionDataset.ContraptionDatasetUnit cdu, BasePart partPrefab)
		{
			BasePart part = InstantiatePart(cdu.x, cdu.y, partPrefab);
			if (cdu.flipped)
			{
				part.SetFlipped(true);
			}
			else
			{
				part.SetRotation((BasePart.GridRotation)cdu.rot);
			}
			return part;
		}

		private BasePart InstantiatePart(int coordX, int coordY, BasePart partPrefab)
		{
			GameObject partObject = Instantiate<GameObject>(partPrefab.gameObject);
			BasePart partComponent = partObject.GetComponent<BasePart>();
			partComponent.PrePlaced();
			m_contraption.SetPartAt(coordX, coordY, partComponent);
			return partComponent;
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
