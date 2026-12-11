using System;
using System.Collections.Generic;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	// A contraption's power network: how many one-shot, powered and pushable
	// parts it has, by part and direction, and the switching of its powered
	// parts and engines. Contraption owns one, made by its field initializer,
	// so the prototype and every Clone() have their own: Clone() is
	// Instantiate, which copies serialized fields only, and these tables were
	// never serialized, so a clone starts with them empty as before.
	//
	// Who fills what, and when:
	// - The one-shot counts: parts add themselves in Initialize and remove
	//   themselves when they are used up or fall off (ChangeOneShotPartAmount);
	//   StartContraption reads the balloon row once to set the balance joints.
	// - The powered and pushable counts: CountActiveParts clears and recounts
	//   them, at start and after a joint breaks.
	// The dictionaries enumerate in insertion order, which the samples print.
	//
	// It holds no reference to Contraption or to any of its fields: the parts
	// and the pig come in as arguments, read where the call was, except in
	// the four methods that switch parts on and off (TurnOffAllPoweredParts,
	// ActivateAllPoweredParts(int), EnableComponentEngines, and
	// UpdateEngineStates, which leads to the last). Those are given the
	// contraption and read its m_parts at every step, as Contraption's own
	// bodies did: SetEnabled runs engine code (particles, audio) that the IL
	// proof cannot follow, so it cannot show that nothing replaces the list
	// during the loop. The method bodies are the ones Contraption had,
	// statement for statement, except that the other methods read m_parts
	// (and m_pig) once, as the arguments their forwarders pass; the IL proof
	// shows that nothing they run before a read can replace either. The
	// connected components the engine switching reads belong to
	// ContraptionJoints and reach these methods through each part's
	// ConnectedComponent.
	internal sealed class ContraptionPower
	{
		private readonly Dictionary<ResourceId, int[]> m_oneShotPartAmount = new Dictionary<ResourceId, int[]>();

		private readonly Dictionary<ResourceId, int[]> m_poweredPartAmount = new Dictionary<ResourceId, int[]>();

		private readonly Dictionary<ResourceId, int[]> m_pushablePartAmount = new Dictionary<ResourceId, int[]>();

		internal Dictionary<ResourceId, int[]> OneShotPartAmount => m_oneShotPartAmount;

		internal void ChangeOneShotPartAmount(ResourceId partId, BasePart.Direction direction, int change)
		{
			int[] countsByDirection;
			if (m_oneShotPartAmount.TryGetValue(partId, out countsByDirection))
			{
				countsByDirection[(int)direction] += change;
			}
			else if (change > 0)
			{
				countsByDirection = new int[8];
				countsByDirection[(int)direction] = change;
				m_oneShotPartAmount[partId] = countsByDirection;
			}
		}

		internal void ChangePoweredPartAmount(ResourceId partId, BasePart.Direction direction, int change)
		{
			int[] countsByDirection;
			if (m_poweredPartAmount.TryGetValue(partId, out countsByDirection))
			{
				countsByDirection[(int)direction] += change;
			}
			else if (change > 0)
			{
				countsByDirection = new int[8];
				countsByDirection[(int)direction] = change;
				m_poweredPartAmount[partId] = countsByDirection;
			}
		}

		internal void ChangePushablePartAmount(ResourceId partId, BasePart.Direction direction, int change)
		{
			int[] countsByDirection;
			if (m_pushablePartAmount.TryGetValue(partId, out countsByDirection))
			{
				countsByDirection[(int)direction] += change;
			}
			else if (change > 0)
			{
				countsByDirection = new int[8];
				countsByDirection[(int)direction] = change;
				m_pushablePartAmount[partId] = countsByDirection;
			}
		}

		internal bool HasActiveParts(ResourceId partId, BasePart.Direction direction)
		{
			return HasOneShotParts(partId, direction) || HasPoweredParts(partId, direction) || HasPushableParts(partId, direction);
		}

		internal bool HasOneShotParts(ResourceId partId, BasePart.Direction direction)
		{
			int[] countsByDirection;
			return m_oneShotPartAmount.TryGetValue(partId, out countsByDirection) && countsByDirection[(int)direction] > 0;
		}

		internal bool HasPoweredParts(ResourceId partId, BasePart.Direction direction)
		{
			int[] countsByDirection;
			return m_poweredPartAmount.TryGetValue(partId, out countsByDirection) && countsByDirection[(int)direction] > 0;
		}

		internal bool HasPushableParts(ResourceId partId, BasePart.Direction direction)
		{
			int[] countsByDirection;
			return m_pushablePartAmount.TryGetValue(partId, out countsByDirection) && countsByDirection[(int)direction] > 0;
		}

		internal int EnginePoweredPartTypeCount()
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

		internal void CountActiveParts(List<BasePart> parts)
		{
			foreach (KeyValuePair<ResourceId, int[]> poweredPartCounts in m_poweredPartAmount)
			{
				Array.Clear(poweredPartCounts.Value, 0, poweredPartCounts.Value.Length);
			}
			foreach (KeyValuePair<ResourceId, int[]> pushablePartCounts in m_pushablePartAmount)
			{
				Array.Clear(pushablePartCounts.Value, 0, pushablePartCounts.Value.Length);
			}
			foreach (BasePart part in parts)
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

		internal bool SomePoweredPartsEnabled(List<BasePart> parts)
		{
			for (int i = 0; i < parts.Count; i++)
			{
				if (parts[i].m_powerConsumption > 0f && parts[i].IsEnabled())
				{
					return true;
				}
			}
			return false;
		}

		internal bool AllPoweredPartsEnabled(List<BasePart> parts)
		{
			bool hasPoweredPart = false;
			for (int i = 0; i < parts.Count; i++)
			{
				if (parts[i].m_powerConsumption > 0f)
				{
					if (!parts[i].IsEnabled() && parts[i].CanBeEnabled())
					{
						return false;
					}
					hasPoweredPart = true;
				}
			}
			return hasPoweredPart;
		}

		internal bool AnyPartsEnabled(ResourceId partId, BasePart.Direction direction, List<BasePart> parts)
		{
			for (int i = 0; i < parts.Count; i++)
			{
				if (parts[i].Id == partId && parts[i].EffectDirection() == direction && parts[i].IsEnabled())
				{
					return true;
				}
			}
			return false;
		}

		internal bool AnyPartsEnabled(ResourceId partId, BasePart.PartTier tier, BasePart.Direction direction, List<BasePart> parts)
		{
			for (int i = 0; i < parts.Count; i++)
			{
				if (parts[i].Id == partId && parts[i].m_partTier == tier && parts[i].EffectDirection() == direction && parts[i].IsEnabled())
				{
					return true;
				}
			}
			return false;
		}

		internal void ActivatePartType(ResourceId partId, BasePart.Direction direction, List<BasePart> parts, BasePart pig)
		{
			if (partId == PartIds.Engine)
			{
				ActivateAllPoweredParts(parts);
			}
			else if (partId == PartIds.Balloon || partId == PartIds.Sandbag)
			{
				ActivateOnePartOfType(partId, parts, pig);
			}
			else
			{
				int disabledToggleCount = 0;
				foreach (BasePart part in parts)
				{
					if (part.Id == partId && part.EffectDirection() == direction && !part.IsEnabled() && part.CanBeEnabled() && part.HasOnOffToggle())
					{
						disabledToggleCount++;
					}
				}
				bool startAll = disabledToggleCount > 0;
				ActivateParts((BasePart part) => part.Id == partId && part.EffectDirection() == direction && (startAll != part.IsEnabled() || !part.HasOnOffToggle()), parts);
			}
		}

		internal void ActivateParts(Func<BasePart, bool> predicate, List<BasePart> parts)
		{
			foreach (BasePart part in new List<BasePart>(parts))
			{
				if (part && predicate(part))
				{
					part.ProcessTouch();
				}
			}
		}

		internal void ActivateOnePartOfType(ResourceId partId, List<BasePart> parts, BasePart pig)
		{
			Vector3 pigComponentCenter = Vector3.zero;
			float pigComponentPartCount = 0f;
			foreach (BasePart part in parts)
			{
				if (part != null && part.ConnectedComponent == pig.ConnectedComponent)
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
			foreach (BasePart candidatePart in parts)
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

		internal void ActivateAllPoweredParts(List<BasePart> parts)
		{
			int disabledPoweredPartCount = 0;
			foreach (BasePart part in parts)
			{
				if (part.CanBeEnabled() && !part.IsEnabled() && part.IsPowered())
				{
					disabledPoweredPartCount++;
				}
			}
			bool enablePoweredParts = disabledPoweredPartCount > 0;
			foreach (BasePart part in parts)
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

		internal void TurnOffAllPoweredParts(Contraption owner)
		{
			for (int i = 0; i < owner.m_parts.Count; i++)
			{
				if (!(owner.m_parts[i] == null))
				{
					if ((owner.m_parts[i].IsPowered() || owner.m_parts[i].IsEngine()) && owner.m_parts[i].IsEnabled())
					{
						owner.m_parts[i].SetEnabled(false);
					}
				}
			}
		}

		internal int ActivateAllPoweredParts(int connectedComponent, Contraption owner)
		{
			int toggleablePoweredPartCount = 0;
			int disabledPoweredPartCount = 0;
			for (int i = 0; i < owner.m_parts.Count; i++)
			{
				if (owner.m_parts[i].ConnectedComponent == connectedComponent && owner.m_parts[i].CanBeEnabled() && !owner.m_parts[i].IsEnabled() && owner.m_parts[i].IsPowered())
				{
					disabledPoweredPartCount++;
				}
			}
			bool enablePoweredParts = disabledPoweredPartCount > 0;
			for (int partIndex = 0; partIndex < owner.m_parts.Count; partIndex++)
			{
				if (owner.m_parts[partIndex].ConnectedComponent == connectedComponent && owner.m_parts[partIndex].CanBeEnabled() && owner.m_parts[partIndex].IsPowered())
				{
					toggleablePoweredPartCount++;
					if (enablePoweredParts)
					{
						if (!owner.m_parts[partIndex].IsEnabled())
						{
							owner.m_parts[partIndex].SetEnabled(true);
						}
					}
					else if (owner.m_parts[partIndex].IsEnabled())
					{
						owner.m_parts[partIndex].SetEnabled(false);
					}
				}
			}
			return toggleablePoweredPartCount;
		}

		internal void UpdateEngineStates(int connectedComponent, Contraption owner)
		{
			int enabledPoweredPartCount = 0;
			for (int i = 0; i < owner.m_parts.Count; i++)
			{
				BasePart part = owner.m_parts[i];
				if (part.ConnectedComponent == connectedComponent && part.CanBeEnabled() && part.IsEnabled() && part.IsPowered())
				{
					enabledPoweredPartCount++;
				}
			}
			EnableComponentEngines(connectedComponent, enabledPoweredPartCount > 0, owner);
		}

		private void EnableComponentEngines(int connectedComponent, bool enable, Contraption owner)
		{
			for (int i = 0; i < owner.m_parts.Count; i++)
			{
				BasePart engineCandidate = owner.m_parts[i];
				if (engineCandidate.IsEngine() && engineCandidate.ConnectedComponent == connectedComponent)
				{
					engineCandidate.SetEnabled(enable);
				}
			}
		}

		internal void InitializeEngines(List<BasePart> parts)
		{
			foreach (BasePart part in parts)
			{
				part.InitializeEngine();
			}
		}

		internal bool HasPoweredPartsRunning(int componentIndex, List<BasePart> parts)
		{
			for (int i = 0; i < parts.Count; i++)
			{
				BasePart part = parts[i];
				if (part.ConnectedComponent == componentIndex && part.IsEnabled() && part.IsPowered())
				{
					return true;
				}
			}
			return false;
		}
	}
}
