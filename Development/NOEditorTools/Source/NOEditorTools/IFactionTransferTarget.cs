namespace NOEditorTools;

public interface IFactionTransferTarget<TFaction> where TFaction : class
{
	bool IsServer { get; }

	bool IsHost { get; }

	bool IsReady { get; }

	bool IsPlayerControlled { get; }

	TFaction Faction { get; set; }

	void FactionChanged(TFaction previous, TFaction destination);

	void ClearCombatTargets();
}
