using System;

namespace NOEditorTools;

public static class FactionTransfer
{
	public static FactionTransferResult Apply<TFaction>(IFactionTransferTarget<TFaction> target, TFaction destination) where TFaction : class
	{
		bool flag = false;
		bool flag2 = false;
		try
		{
			if (destination == null)
			{
				return Result(FactionTransferStatus.MissingFaction, "Destination faction is unavailable.");
			}
			if (target == null || !target.IsReady)
			{
				return Result(FactionTransferStatus.Unavailable, "Not spawned, disabled, or inactive.");
			}
			if (!target.IsServer)
			{
				return Result(FactionTransferStatus.ClientOnly, "Only the server can change ownership.");
			}
			if (target.IsPlayerControlled)
			{
				return Result(FactionTransferStatus.PlayerControlled, "Occupied player aircraft cannot change teams with this outcome.");
			}
			TFaction faction = target.Faction;
			if (faction == destination)
			{
				return Result(FactionTransferStatus.AlreadyOwned, "Already belongs to the destination faction.");
			}
			bool isHost = target.IsHost;
			flag2 = true;
			target.Faction = destination;
			flag = true;
			if (!isHost)
			{
				target.FactionChanged(faction, destination);
			}
			target.ClearCombatTargets();
			return new FactionTransferResult(FactionTransferStatus.Transferred, changed: true, "Ownership changed.");
		}
		catch (Exception ex)
		{
			try
			{
				flag = flag || (flag2 && target != null && target.Faction == destination);
			}
			catch
			{
			}
			return new FactionTransferResult(FactionTransferStatus.Failed, flag, (flag ? "Ownership changed, but follow-up failed: " : "Transfer failed: ") + ex.Message);
		}
	}

	private static FactionTransferResult Result(FactionTransferStatus status, string detail)
	{
		return new FactionTransferResult(status, changed: false, detail);
	}
}
