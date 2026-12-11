using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Replay;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	public partial class Contraption
	{
		public int EnginePoweredPartTypeCount()
		{
			int poweredTypeDirectionCount = 0;
			foreach (KeyValuePair<ResourceId, int[]> poweredPartCounts in m_poweredPartAmount)
			{
				if (poweredPartCounts.Key != PartIds.Bellows)
				{
					if (poweredPartCounts.Value[0] > 0)
					{
						poweredTypeDirectionCount++;
					}
					if (poweredPartCounts.Value[1] > 0)
					{
						poweredTypeDirectionCount++;
					}
					if (poweredPartCounts.Value[2] > 0)
					{
						poweredTypeDirectionCount++;
					}
					if (poweredPartCounts.Value[3] > 0)
					{
						poweredTypeDirectionCount++;
					}
				}
			}
			return poweredTypeDirectionCount;
		}

		public void CountActiveParts()
		{
			foreach (KeyValuePair<ResourceId, int[]> poweredPartCounts in m_poweredPartAmount)
			{
				Array.Clear(poweredPartCounts.Value, 0, poweredPartCounts.Value.Length);
			}
			foreach (KeyValuePair<ResourceId, int[]> pushablePartCounts in m_pushablePartAmount)
			{
				Array.Clear(pushablePartCounts.Value, 0, pushablePartCounts.Value.Length);
			}
			foreach (BasePart part in m_parts)
			{
				if (part.CanBeEnabled() && !part.IsEngine())
				{
					if (part.IsPowered())
					{
						ChangePoweredPartAmount(part.Id, part.EffectDirection(), 1);
					}
					else
					{
						ChangePushablePartAmount(part.Id, part.EffectDirection(), 1);
					}
				}
			}
		}

		public bool SomePoweredPartsEnabled()
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].m_powerConsumption > 0f && m_parts[i].IsEnabled())
				{
					return true;
				}
			}
			return false;
		}

		public bool AllPoweredPartsEnabled()
		{
			bool hasPoweredPart = false;
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].m_powerConsumption > 0f)
				{
					if (!m_parts[i].IsEnabled() && m_parts[i].CanBeEnabled())
					{
						return false;
					}
					hasPoweredPart = true;
				}
			}
			return hasPoweredPart;
		}

		public bool AnyPartsEnabled(ResourceId partId, BasePart.Direction direction)
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].Id == partId && m_parts[i].EffectDirection() == direction && m_parts[i].IsEnabled())
				{
					return true;
				}
			}
			return false;
		}

		public bool AnyPartsEnabled(ResourceId partId, BasePart.PartTier tier, BasePart.Direction direction)
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].Id == partId && m_parts[i].m_partTier == tier && m_parts[i].EffectDirection() == direction && m_parts[i].IsEnabled())
				{
					return true;
				}
			}
			return false;
		}

		public void ActivatePartType(ResourceId partId, BasePart.Direction direction)
		{
			if (partId == PartIds.Engine)
			{
				ActivateAllPoweredParts();
			}
			else if (partId == PartIds.Balloon || partId == PartIds.Sandbag)
			{
				ActivateOnePartOfType(partId);
			}
			else
			{
				int disabledToggleCount = 0;
				foreach (BasePart part in m_parts)
				{
					if (part.Id == partId && part.EffectDirection() == direction && !part.IsEnabled() && part.CanBeEnabled() && part.HasOnOffToggle())
					{
						disabledToggleCount++;
					}
				}
				bool startAll = disabledToggleCount > 0;
				ActivateParts((BasePart part) => part.Id == partId && part.EffectDirection() == direction && (startAll != part.IsEnabled() || !part.HasOnOffToggle()));
			}
		}

		public void ActivateParts(Func<BasePart, bool> predicate)
		{
			foreach (BasePart part in new List<BasePart>(m_parts))
			{
				if (part && predicate(part))
				{
					part.ProcessTouch();
				}
			}
		}

		private void ActivateOnePartOfType(ResourceId partId)
		{
			Vector3 pigComponentCenter = Vector3.zero;
			float pigComponentPartCount = 0f;
			foreach (BasePart part in m_parts)
			{
				if (part != null && part.ConnectedComponent == m_pig.ConnectedComponent)
				{
					pigComponentCenter += part.transform.position;
					pigComponentPartCount += 1f;
				}
			}
			if (pigComponentPartCount > 0f)
			{
				pigComponentCenter /= pigComponentPartCount;
			}
			float farthestDistance = 0f;
			BasePart farthestMatchingPart = null;
			foreach (BasePart candidatePart in m_parts)
			{
				if (candidatePart && candidatePart.Id == partId)
				{
					if (candidatePart.Id != PartIds.Sandbag || candidatePart.GetComponent<Sandbag>().IsAttached())
					{
						float distanceFromCenter = Vector3.Distance(candidatePart.transform.position, pigComponentCenter);
						if (distanceFromCenter > farthestDistance)
						{
							farthestDistance = distanceFromCenter;
							farthestMatchingPart = candidatePart;
						}
					}
				}
			}
			if (farthestMatchingPart)
			{
				farthestMatchingPart.ProcessTouch();
			}
		}

		public void ActivateAllPoweredParts()
		{
			int disabledPoweredPartCount = 0;
			foreach (BasePart part in m_parts)
			{
				if (part.CanBeEnabled() && !part.IsEnabled() && part.IsPowered())
				{
					disabledPoweredPartCount++;
				}
			}
			bool enablePoweredParts = disabledPoweredPartCount > 0;
			foreach (BasePart part in m_parts)
			{
				if (part.CanBeEnabled() && part.IsPowered())
				{
					if (enablePoweredParts)
					{
						if (!part.IsEnabled())
						{
							part.SetEnabled(true);
						}
					}
					else if (part.IsEnabled())
					{
						part.SetEnabled(false);
					}
				}
			}
		}

		public void TurnOffAllPoweredParts()
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (!(m_parts[i] == null))
				{
					if ((m_parts[i].IsPowered() || m_parts[i].IsEngine()) && m_parts[i].IsEnabled())
					{
						m_parts[i].SetEnabled(false);
					}
				}
			}
		}

		public int ActivateAllPoweredParts(int connectedComponent)
		{
			int toggleablePoweredPartCount = 0;
			int disabledPoweredPartCount = 0;
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].ConnectedComponent == connectedComponent && m_parts[i].CanBeEnabled() && !m_parts[i].IsEnabled() && m_parts[i].IsPowered())
				{
					disabledPoweredPartCount++;
				}
			}
			bool enablePoweredParts = disabledPoweredPartCount > 0;
			for (int partIndex = 0; partIndex < m_parts.Count; partIndex++)
			{
				if (m_parts[partIndex].ConnectedComponent == connectedComponent && m_parts[partIndex].CanBeEnabled() && m_parts[partIndex].IsPowered())
				{
					toggleablePoweredPartCount++;
					if (enablePoweredParts)
					{
						if (!m_parts[partIndex].IsEnabled())
						{
							m_parts[partIndex].SetEnabled(true);
						}
					}
					else if (m_parts[partIndex].IsEnabled())
					{
						m_parts[partIndex].SetEnabled(false);
					}
				}
			}
			return toggleablePoweredPartCount;
		}

		public void UpdateEngineStates(int connectedComponent)
		{
			int enabledPoweredPartCount = 0;
			for (int i = 0; i < m_parts.Count; i++)
			{
				BasePart part = m_parts[i];
				if (part.ConnectedComponent == connectedComponent && part.CanBeEnabled() && part.IsEnabled() && part.IsPowered())
				{
					enabledPoweredPartCount++;
				}
			}
			EnableComponentEngines(connectedComponent, enabledPoweredPartCount > 0);
		}

		private void EnableComponentEngines(int connectedComponent, bool enable)
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				BasePart engineCandidate = m_parts[i];
				if (engineCandidate.IsEngine() && engineCandidate.ConnectedComponent == connectedComponent)
				{
					engineCandidate.SetEnabled(enable);
				}
			}
		}

		private void InitializeEngines()
		{
			foreach (BasePart part in m_parts)
			{
				part.InitializeEngine();
			}
		}

		public bool HasComponentEngine(int componentIndex)
		{
			return componentIndex >= 0 && componentIndex < m_connectedComponents.Count && m_connectedComponents[componentIndex].hasEngine;
		}

		public int ComponentPartCount(int componentIndex)
		{
			if (componentIndex >= 0 && componentIndex < m_connectedComponents.Count)
			{
				return m_connectedComponents[componentIndex].partCount;
			}
			return 0;
		}

		public bool HasPoweredPartsRunning(int componentIndex)
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				BasePart part = m_parts[i];
				if (part.ConnectedComponent == componentIndex && part.IsEnabled() && part.IsPowered())
				{
					return true;
				}
			}
			return false;
		}
	}
}
