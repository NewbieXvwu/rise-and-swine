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

		public void CountActiveParts() => m_power.CountActiveParts(this);

		public bool SomePoweredPartsEnabled() => m_power.SomePoweredPartsEnabled(this);

		public bool AllPoweredPartsEnabled() => m_power.AllPoweredPartsEnabled(this);

		public bool AnyPartsEnabled(ResourceId partId, BasePart.Direction direction) => m_power.AnyPartsEnabled(partId, direction, this);

		public bool AnyPartsEnabled(ResourceId partId, BasePart.PartTier tier, BasePart.Direction direction) => m_power.AnyPartsEnabled(partId, tier, direction, this);

		public void ActivatePartType(ResourceId partId, BasePart.Direction direction) => m_power.ActivatePartType(partId, direction, this);

		public void ActivateParts(Func<BasePart, bool> predicate) => m_power.ActivateParts(predicate, m_parts);

		public void ActivateAllPoweredParts() => m_power.ActivateAllPoweredParts(this);

		public void TurnOffAllPoweredParts() => m_power.TurnOffAllPoweredParts(this);

		public int ActivateAllPoweredParts(int connectedComponent) => m_power.ActivateAllPoweredParts(connectedComponent, this);

		public void UpdateEngineStates(int connectedComponent) => m_power.UpdateEngineStates(connectedComponent, this);

		public bool HasComponentEngine(int componentIndex) => m_joints.HasComponentEngine(componentIndex);

		public int ComponentPartCount(int componentIndex) => m_joints.ComponentPartCount(componentIndex);

		public bool HasPoweredPartsRunning(int componentIndex) => m_power.HasPoweredPartsRunning(componentIndex, this);
	}
}
