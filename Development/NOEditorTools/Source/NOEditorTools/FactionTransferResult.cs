namespace NOEditorTools;

public sealed class FactionTransferResult
{
	public FactionTransferStatus Status { get; private set; }

	public bool OwnershipChanged { get; private set; }

	public string Detail { get; private set; }

	internal FactionTransferResult(FactionTransferStatus status, bool changed, string detail)
	{
		Status = status;
		OwnershipChanged = changed;
		Detail = detail;
	}
}
