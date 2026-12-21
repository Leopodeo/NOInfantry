namespace NOEditorTools.Transport;

public interface ITransportEvidenceProvider
{
	bool TryObserve(Unit payload, out CargoEvidence evidence);
}
