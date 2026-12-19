namespace Interview
{
	public class DocumentRecord
	{
		public string Name { get; set; } = string.Empty;
		public string Path { get; set; } = string.Empty;
		public string Category { get; set; } = string.Empty;

		// Build a browser-safe URL from the relative CSV path
		public string WebUrl
		{
			get
			{
				string normalized = Path.Replace('\\', '/').TrimStart('/');
				string[] segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
				return "/" + string.Join("/", segments.Select(Uri.EscapeDataString));
			}
		}
	}
}
