using System.Text;

namespace Interview
{
	public class DocumentService
	{
		public const string DOCS_FOLDER = "Docs";
		private const string CSV_FILENAME = "Documents.csv";

		private static readonly object _fileLock = new object();
		
		private readonly string _rootPath;
		private readonly string _csvPath;
		private readonly ILogger<DocumentService> _logger;

		public DocumentService(IWebHostEnvironment environment, ILogger<DocumentService> logger)
		{
			_rootPath = environment.ContentRootPath;
			_csvPath = Path.Combine(_rootPath, CSV_FILENAME);
			_logger = logger;
		}

		public List<DocumentRecord> GetDocuments()
		{
			List<DocumentRecord> documents = new List<DocumentRecord>();

			try
			{
				// Read CSV lines under lock
				string[] lines;
				lock (_fileLock)
				{
					if (!File.Exists(_csvPath))
						return documents;

					lines = File.ReadAllLines(_csvPath);
				}

				// Parse each row after the header
				for (int i = 1; i < lines.Length; i++)
				{
					string line = lines[i];
					if (string.IsNullOrWhiteSpace(line))
						continue;

					List<string> fields = ParseCsvLine(line);
					if (fields.Count < 3)
						continue;

					documents.Add(new DocumentRecord
					{
						Name = fields[0].Trim(),
						Path = fields[1].Trim(),
						Category = fields[2].Trim()
					});
				}
			}
			catch (Exception ex)
			{
				_logger.LogError(ex, "Failed to read {CsvFile}.", CSV_FILENAME);
			}

			return documents;
		}

		private static List<string> ParseCsvLine(string line)
		{
			List<string> fields = new List<string>();
			StringBuilder current = new StringBuilder();
			bool inQuotes = false;

			for (int i = 0; i < line.Length; i++)
			{
				char c = line[i];

				if (inQuotes)
				{
					if (c == '"')
					{
						if (i + 1 < line.Length && line[i + 1] == '"') // Escaped quote ("")
						{
							current.Append('"');
							i++;
						}
						else
						{
							inQuotes = false;
						}
					}
					else
					{
						current.Append(c);
					}
				}
				else
				{
					if (c == '"')
					{
						inQuotes = true;
					}
					else if (c == ',')
					{
						fields.Add(current.ToString());
						current.Clear();
					}
					else
					{
						current.Append(c);
					}
				}
			}

			fields.Add(current.ToString());
			return fields;
		}
	}
}
