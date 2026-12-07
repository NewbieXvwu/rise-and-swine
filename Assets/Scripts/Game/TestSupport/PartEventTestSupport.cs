#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Store;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Edit mode checks of the part events, which carry a ResourceId since
	/// I2-5e of the resource IDs note, for PartEventTests, which lives in an
	/// asmdef and calls these through reflection. Each check returns what
	/// went wrong, or null. Only the check's own handlers are connected, and
	/// they are disconnected again; no object is made.
	/// </summary>
	public static class PartEventTestSupport
	{
		// Arbitrary payloads besides the part, to see they arrive unchanged.
		private const int PartCount = 7;
		private const int SkinIndex = 3;
		private static readonly Vector3 s_position = new Vector3(1.5f, -2f, 0.25f);

		/// <summary>
		/// Each of the eight part events, sent with no part, with every part
		/// of the frozen table and with a mod's part, reaches a subscriber
		/// once, with the same part and the rest of its payload unchanged.
		/// </summary>
		public static string CheckEventsDeliverTheirPart()
		{
			List<string> errors = new List<string>();
			List<ResourceId> parts = new List<ResourceId> { ResourceId.None };
			parts.AddRange(LegacyPartIds.InLegacyOrder.Select(row => row.Id));
			parts.Add(ResourceId.Parse("test:part_event"));
			foreach (ResourceId part in parts)
			{
				// Each delivery is compared with the values passed to the
				// constructor, not with the event the constructor made, so a
				// constructor or a send that drops or rewrites a field fails.
				RoundTrip(part, new PartPlacedEvent(part, BasePart.PartTier.Legendary, s_position), received => received.partId == part && received.partTier == BasePart.PartTier.Legendary && received.position == s_position, errors);
				RoundTrip(part, new PartRemovedEvent(part, s_position), received => received.partId == part && received.position == s_position, errors);
				// A class: the subscriber gets the very object that was sent.
				PartSelectedEvent selected = new PartSelectedEvent(part);
				RoundTrip(part, selected, received => received == selected && received.partId == part, errors);
				RoundTrip(part, new PartCountChanged(part, PartCount), received => received.partId == part && received.count == PartCount, errors);
				RoundTrip(part, new GadgetControlEvent(part, BasePart.Direction.Left), received => received.partId == part && received.direction == BasePart.Direction.Left, errors);
				RoundTrip(part, new DragStartedEvent(part), received => received.partId == part, errors);
				RoundTrip(part, new DraggingPartEvent(part, s_position), received => received.partId == part && received.position == s_position, errors);
				RoundTrip(part, new CustomizePartUI.PartCustomizationEvent(part, SkinIndex), received => received.customizedPart == part && received.customPartIndex == SkinIndex, errors);
			}
			return Report(errors);
		}

		/// <summary>
		/// Every gadget button of the flight menu stores a part of the frozen
		/// table. A button sends LegacyPartIds.ToId of its part, and
		/// LevelManager turns the ID back with TryToLegacy before it activates
		/// the parts; the table checks prove that round trip for its rows, so
		/// a button outside them (Unknown, MAX or an integer without a row)
		/// would activate other parts than before.
		/// </summary>
		public static string CheckGadgetButtons(Object flightMenu)
		{
			List<string> errors = new List<string>();
			GadgetButton[] buttons = ((GameObject)flightMenu).GetComponentsInChildren<GadgetButton>(true);
			if (buttons.Length == 0)
			{
				errors.Add($"{flightMenu.name} has no gadget buttons");
			}
			HashSet<int> integers = new HashSet<int>(LegacyPartIds.InLegacyOrder.Select(row => row.Integer));
			foreach (GadgetButton button in buttons)
			{
				int stored = (int)button.m_partType;
				if (!integers.Contains(stored) || !LegacyPartIds.ToId(stored).IsValid)
				{
					errors.Add($"{button.name}: part {stored} is not in the frozen table");
				}
			}
			return Report(errors);
		}

		private static void RoundTrip<T>(ResourceId part, T sent, Func<T, bool> asPassed, List<string> errors) where T : EventManager.Event
		{
			List<T> received = new List<T>();
			EventManager.OnEvent<T> handler = data => received.Add(data);
			EventManager.Connect(handler);
			try
			{
				EventManager.Send(sent);
			}
			finally
			{
				EventManager.Disconnect(handler);
			}
			if (received.Count != 1)
			{
				errors.Add($"{typeof(T).Name} with '{part}': {received.Count} deliveries of one send");
			}
			else if (!asPassed(received[0]))
			{
				errors.Add($"{typeof(T).Name} with '{part}': received with a different payload than its constructor was given");
			}
		}

		private static string Report(List<string> errors)
		{
			return errors.Count == 0 ? null : string.Join("\n", errors);
		}
	}
}
#endif
