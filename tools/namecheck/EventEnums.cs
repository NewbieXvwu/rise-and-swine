using System.Numerics;

namespace NameCheck;

/// <summary>
/// The two enums an EventSender stores as numbers in prefabs and scenes:
/// EventProperty.EventType (m_event.m_eventType) and the UIEvent.Type a UI
/// event sends (parsed from its first parameter). They are found from the
/// declared types of EventSender's members, not by their names, so moving
/// UIEvent into a namespace does not affect the checks.
/// </summary>
internal sealed class EventEnums
{
	public required ModelType EventType { get; init; }
	public required IReadOnlyList<(ModelEnumMember Member, BigInteger Value)> EventValues { get; init; }
	public required ModelType UiType { get; init; }
	public required IReadOnlyList<(ModelEnumMember Member, BigInteger Value)> UiValues { get; init; }

	public static EventEnums? Find(CodeModel model, List<string> problems)
	{
		var sender = model.BySimpleName("EventSender");
		if (sender == null)
		{
			problems.Add("Assets/Scripts: class EventSender not found");
			return null;
		}
		var eventProperty = model.FindField(sender, "m_event") is { } eventField
			? model.ResolveQualifiedTypeName(eventField.TypeName, sender)
			: null;
		var eventType = eventProperty != null && model.FindField(eventProperty, "m_eventType") is { } typeField
			? model.ResolveQualifiedTypeName(typeField.TypeName, eventProperty)
			: null;
		var uiType = model.FindProperty(sender, "UIEventType") is { } uiProperty
			? model.ResolveQualifiedTypeName(uiProperty.TypeName, sender)
			: null;
		if (eventType is not { IsEnum: true } || uiType is not { IsEnum: true })
		{
			problems.Add($"{sender.FilePath}: cannot find the enum types of EventSender.m_event.m_eventType and EventSender.UIEventType");
			return null;
		}
		var eventValues = model.EnumValues(eventType, problems);
		var uiValues = model.EnumValues(uiType, problems);
		if (eventValues == null || uiValues == null)
		{
			return null;
		}
		return new EventEnums { EventType = eventType, EventValues = eventValues, UiType = uiType, UiValues = uiValues };
	}
}
