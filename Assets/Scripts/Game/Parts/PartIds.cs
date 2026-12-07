using RiseAndSwine.Modding;

namespace RiseAndSwine.Parts
{
	/// <summary>
	/// The resource IDs of the game's own parts, for code to compare with
	/// (<c>part.Id == PartIds.Balloon</c>). Each is read from
	/// <see cref="LegacyPartIds" />, so the two cannot disagree. A field is
	/// named after its enum member, except that the code style writes
	/// <c>TNT</c> as <see cref="Tnt" />.
	/// </summary>
	public static class PartIds
	{
		public static readonly ResourceId Balloon = LegacyPartIds.ToId(BasePart.PartType.Balloon);
		public static readonly ResourceId Balloons2 = LegacyPartIds.ToId(BasePart.PartType.Balloons2);
		public static readonly ResourceId Balloons3 = LegacyPartIds.ToId(BasePart.PartType.Balloons3);
		public static readonly ResourceId Fan = LegacyPartIds.ToId(BasePart.PartType.Fan);
		public static readonly ResourceId WoodenFrame = LegacyPartIds.ToId(BasePart.PartType.WoodenFrame);
		public static readonly ResourceId Bellows = LegacyPartIds.ToId(BasePart.PartType.Bellows);
		public static readonly ResourceId CartWheel = LegacyPartIds.ToId(BasePart.PartType.CartWheel);
		public static readonly ResourceId Basket = LegacyPartIds.ToId(BasePart.PartType.Basket);
		public static readonly ResourceId Sandbag = LegacyPartIds.ToId(BasePart.PartType.Sandbag);
		public static readonly ResourceId Pig = LegacyPartIds.ToId(BasePart.PartType.Pig);
		public static readonly ResourceId Sandbag2 = LegacyPartIds.ToId(BasePart.PartType.Sandbag2);
		public static readonly ResourceId Sandbag3 = LegacyPartIds.ToId(BasePart.PartType.Sandbag3);
		public static readonly ResourceId Propeller = LegacyPartIds.ToId(BasePart.PartType.Propeller);
		public static readonly ResourceId Wings = LegacyPartIds.ToId(BasePart.PartType.Wings);
		public static readonly ResourceId Tailplane = LegacyPartIds.ToId(BasePart.PartType.Tailplane);
		public static readonly ResourceId Engine = LegacyPartIds.ToId(BasePart.PartType.Engine);
		public static readonly ResourceId Rocket = LegacyPartIds.ToId(BasePart.PartType.Rocket);
		public static readonly ResourceId MetalFrame = LegacyPartIds.ToId(BasePart.PartType.MetalFrame);
		public static readonly ResourceId SmallWheel = LegacyPartIds.ToId(BasePart.PartType.SmallWheel);
		public static readonly ResourceId MetalWing = LegacyPartIds.ToId(BasePart.PartType.MetalWing);
		public static readonly ResourceId MetalTail = LegacyPartIds.ToId(BasePart.PartType.MetalTail);
		public static readonly ResourceId Rotor = LegacyPartIds.ToId(BasePart.PartType.Rotor);
		public static readonly ResourceId MotorWheel = LegacyPartIds.ToId(BasePart.PartType.MotorWheel);
		public static readonly ResourceId Tnt = LegacyPartIds.ToId(BasePart.PartType.TNT);
		public static readonly ResourceId EngineSmall = LegacyPartIds.ToId(BasePart.PartType.EngineSmall);
		public static readonly ResourceId EngineBig = LegacyPartIds.ToId(BasePart.PartType.EngineBig);
		public static readonly ResourceId NormalWheel = LegacyPartIds.ToId(BasePart.PartType.NormalWheel);
		public static readonly ResourceId Spring = LegacyPartIds.ToId(BasePart.PartType.Spring);
		public static readonly ResourceId Umbrella = LegacyPartIds.ToId(BasePart.PartType.Umbrella);
		public static readonly ResourceId Rope = LegacyPartIds.ToId(BasePart.PartType.Rope);
		public static readonly ResourceId CokeBottle = LegacyPartIds.ToId(BasePart.PartType.CokeBottle);
		public static readonly ResourceId KingPig = LegacyPartIds.ToId(BasePart.PartType.KingPig);
		public static readonly ResourceId RedRocket = LegacyPartIds.ToId(BasePart.PartType.RedRocket);
		public static readonly ResourceId SodaBottle = LegacyPartIds.ToId(BasePart.PartType.SodaBottle);
		public static readonly ResourceId PoweredUmbrella = LegacyPartIds.ToId(BasePart.PartType.PoweredUmbrella);
		public static readonly ResourceId Egg = LegacyPartIds.ToId(BasePart.PartType.Egg);
		public static readonly ResourceId JetEngine = LegacyPartIds.ToId(BasePart.PartType.JetEngine);
		public static readonly ResourceId ObsoleteWheel = LegacyPartIds.ToId(BasePart.PartType.ObsoleteWheel);
		public static readonly ResourceId SpringBoxingGlove = LegacyPartIds.ToId(BasePart.PartType.SpringBoxingGlove);
		public static readonly ResourceId StickyWheel = LegacyPartIds.ToId(BasePart.PartType.StickyWheel);
		public static readonly ResourceId GrapplingHook = LegacyPartIds.ToId(BasePart.PartType.GrapplingHook);
		public static readonly ResourceId Pumpkin = LegacyPartIds.ToId(BasePart.PartType.Pumpkin);
		public static readonly ResourceId Kicker = LegacyPartIds.ToId(BasePart.PartType.Kicker);
		public static readonly ResourceId Gearbox = LegacyPartIds.ToId(BasePart.PartType.Gearbox);
		public static readonly ResourceId GoldenPig = LegacyPartIds.ToId(BasePart.PartType.GoldenPig);
		public static readonly ResourceId PointLight = LegacyPartIds.ToId(BasePart.PartType.PointLight);
		public static readonly ResourceId SpotLight = LegacyPartIds.ToId(BasePart.PartType.SpotLight);
		public static readonly ResourceId TimeBomb = LegacyPartIds.ToId(BasePart.PartType.TimeBomb);
	}
}
