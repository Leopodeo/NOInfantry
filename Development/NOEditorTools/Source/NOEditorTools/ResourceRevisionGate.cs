namespace NOEditorTools;

public sealed class ResourceRevisionGate
{
	public uint Identity { get; private set; }

	public uint Revision { get; private set; }

	public bool Accept(uint identity, uint revision)
	{
		if (identity == 0 || revision == 0)
		{
			return false;
		}
		if (identity != Identity)
		{
			Identity = identity;
			Revision = 0u;
		}
		if (revision <= Revision)
		{
			return false;
		}
		Revision = revision;
		return true;
	}
}
