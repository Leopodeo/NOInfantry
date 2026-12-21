namespace NOEditorTools.Transport;

public sealed class CargoEvidence
{
	public Unit Payload;

	public Unit Carrier;

	public string CarrierName;

	public string CarrierFaction;

	public TransportMode Method;

	public GlobalPosition Origin;

	public float TransportTime;

	public bool Released;
}
