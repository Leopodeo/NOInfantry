using System.Collections.Generic;

namespace NOEditorTools.Transport;

public interface ITransportCargoSource : ITransportEvidenceProvider
{
	IEnumerable<CargoEvidence> ReleasedCargoSince(float missionTime);
}
