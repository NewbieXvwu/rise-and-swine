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
		public int EnginePoweredPartTypeCount() => m_power.EnginePoweredPartTypeCount();

		public void CountActiveParts() => m_power.CountActiveParts(m_parts);

		public bool SomePoweredPartsEnabled() => m_power.SomePoweredPartsEnabled(m_parts);

		public bool AllPoweredPartsEnabled() => m_power.AllPoweredPartsEnabled(m_parts);

		public bool AnyPartsEnabled(ResourceId partId, BasePart.Direction direction) => m_power.AnyPartsEnabled(partId, direction, m_parts);

		public bool AnyPartsEnabled(ResourceId partId, BasePart.PartTier tier, BasePart.Direction direction) => m_power.AnyPartsEnabled(partId, tier, direction, m_parts);

		public void ActivatePartType(ResourceId partId, BasePart.Direction direction) => m_power.ActivatePartType(partId, direction, m_parts, m_pig);

		public void ActivateParts(Func<BasePart, bool> predicate) => m_power.ActivateParts(predicate, m_parts);

		public void ActivateAllPoweredParts() => m_power.ActivateAllPoweredParts(m_parts);

		public void TurnOffAllPoweredParts() => m_power.TurnOffAllPoweredParts(m_parts);

		public int ActivateAllPoweredParts(int connectedComponent) => m_power.ActivateAllPoweredParts(connectedComponent, m_parts);

		public void UpdateEngineStates(int connectedComponent) => m_power.UpdateEngineStates(connectedComponent, m_parts);

		public bool HasComponentEngine(int componentIndex) => m_joints.HasComponentEngine(componentIndex);

		public int ComponentPartCount(int componentIndex) => m_joints.ComponentPartCount(componentIndex);

		public bool HasPoweredPartsRunning(int componentIndex) => m_power.HasPoweredPartsRunning(componentIndex, m_parts);
	}
}
