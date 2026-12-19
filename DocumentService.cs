using System.Text;

namespace Interview
{
	public class DocumentService
	{
		public const string DOCS_FOLDER = "Docs";

		private const string CSV_FILENAME = "Documents.csv";
		private const string CSV_HEADER = "Name,Path,Category";
		private const string PDF_EXTENSION = ".pdf";
		public const long MAX_BATCH_BYTES = 100 * 1024 * 1024;
		private const long MAX_FILE_SIZE_BYTES = 25 * 1024 * 1024;

		private static readonly byte[] PDF_MAGIC_BYTES = Encoding.ASCII.GetBytes("%PDF-");
		private static readonly object _fileLock = new object();

		private readonly string _rootPath;
		private readonly string _csvPath;
		private readonly string _docsRootPath;
		private readonly ILogger<DocumentService> _logger;

		// Set the CSV and document paths
		public DocumentService(IWebHostEnvironment environment, ILogger<DocumentService> logger)
		{
			_rootPath = environment.ContentRootPath;
			_csvPath = Path.Combine(_rootPath, CSV_FILENAME);
			_docsRootPath = Path.GetFullPath(Path.Combine(_rootPath, DOCS_FOLDER));
			_logger = logger;
		}

		// Load the document list
		public List<DocumentRecord> GetDocuments()
		{
			try
			{
				lock (_fileLock)
				{
					return ReadCSV();
				}
			}
			catch (Exception ex)
			{
				_logger.LogError(ex, "Failed to read {CsvFile}.", CSV_FILENAME);
			}

			return new List<DocumentRecord>();
		}

		// Get the list of categories
		public List<string> GetCategories(IEnumerable<DocumentRecord> documents)
		{
			// Always include the default categories
			HashSet<string> categories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
			{
				"Supporting Documents",
				"Signatures"
			};

			foreach (DocumentRecord doc in documents)
			{
				if (!string.IsNullOrWhiteSpace(doc.Category))
					categories.Add(doc.Category.Trim());
			}

			return categories.OrderBy(c => c).ToList();
		}

		// Upload the PDFs and update the CSV
		public async Task<(bool Success, string Message)> UploadDocumentsAsync(
			string? name,
			string category,
			List<IFormFile>? files)
		{
			// Check required inputs
			string cleanName = (name ?? string.Empty).Trim();
			string cleanCategory = (category ?? string.Empty).Trim();

			if (string.IsNullOrWhiteSpace(cleanCategory))
				return (false, "Please enter a category.");

			if (files == null || files.Count == 0)
				return (false, "Please select a PDF file.");

			if (files.Sum(file => file.Length) > MAX_BATCH_BYTES)
				return (false, "Please select no more than 100 MB of files at a time.");

			// Get the folder for this category
			string subfolder = GetCategorySubfolder(cleanCategory);
			string targetDirectory = Path.GetFullPath(Path.Combine(_docsRootPath, subfolder));

			if (!IsPathInsideDirectory(targetDirectory, _docsRootPath))
				return (false, "Please enter a valid category.");

			List<DocumentRecord> addedRecords = new List<DocumentRecord>();
			List<string> savedFullPaths = new List<string>();
			List<string> skippedReasons = new List<string>();

			try
			{
				Directory.CreateDirectory(targetDirectory);

				// Check each file before saving it
				foreach (IFormFile file in files)
				{
					string originalName = Path.GetFileName(file.FileName);

					if (file.Length == 0)
					{
						skippedReasons.Add($"\"{originalName}\" is empty");
						continue;
					}

					if (file.Length > MAX_FILE_SIZE_BYTES)
					{
						skippedReasons.Add($"\"{originalName}\" is larger than 25 MB");
						continue;
					}

					string extension = Path.GetExtension(originalName);
					if (!string.Equals(extension, PDF_EXTENSION, StringComparison.OrdinalIgnoreCase))
					{
						skippedReasons.Add($"\"{originalName}\" is not a PDF");
						continue;
					}

					if (!await HasPdfHeaderAsync(file))
					{
						skippedReasons.Add($"\"{originalName}\" is not a valid PDF");
						continue;
					}

					// Only use the entered name for a single file
					string displayName = Path.GetFileNameWithoutExtension(originalName).Trim();
					if (files.Count == 1 && !string.IsNullOrWhiteSpace(cleanName))
						displayName = cleanName;

					if (string.IsNullOrWhiteSpace(displayName))
						displayName = "Document";

					// Clean filename and avoid overwriting existing files
					string safeFileName = SanitizeFileName(originalName);
					string savedFullPath = GetUniqueFilePath(targetDirectory, safeFileName);

					await using (FileStream stream = new FileStream(savedFullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
					{
						await file.CopyToAsync(stream);
					}

					savedFullPaths.Add(savedFullPath);

					// Store the path relative to the project folder
					string relativePath = Path.GetRelativePath(_rootPath, savedFullPath).Replace('/', '\\');
					addedRecords.Add(new DocumentRecord
					{
						Name = displayName,
						Path = relativePath,
						Category = cleanCategory
					});
				}

				if (addedRecords.Count == 0) // No files saved
				{
					string reasonSummary = skippedReasons.Count > 0
						? $"Error: {string.Join(". ", skippedReasons)}."
						: "Please select a valid PDF file.";
					return (false, reasonSummary);
				}

				// Update CSV with the new entries
				lock (_fileLock)
				{
					List<DocumentRecord> existing = ReadCSV();
					existing.AddRange(addedRecords);
					WriteCSV(existing);
				}

				// Include any files we skipped
				string successText = addedRecords.Count == 1
					? $"Uploaded \"{addedRecords[0].Name}\"."
					: $"Uploaded {addedRecords.Count} documents.";

				if (skippedReasons.Count > 0)
					return (true, $"{successText} Skipped: {string.Join(". ", skippedReasons)}.");

				return (true, successText);
			}
			catch (Exception ex)
			{
				// Clean up any files written before the error
				foreach (string filePath in savedFullPaths)
				{
					if (!File.Exists(filePath))
						continue;

					try
					{
						File.Delete(filePath);
					}
					catch (Exception cleanupEx)
					{
						_logger.LogError(cleanupEx, "Failed to clean up file after upload error: {FilePath}", filePath);
					}
				}

				_logger.LogError(ex, "Failed to upload documents to category \"{Category}\".", cleanCategory);
				return (false, "Error: Unable to upload documents.");
			}
		}

		// Change the name in the CSV and keep the original PDF path
		public (bool Success, string Message) RenameDocument(string relativePath, string newName)
		{
			if (string.IsNullOrWhiteSpace(newName))
				return (false, "Please enter a document name.");

			if (newName.Contains('\r') || newName.Contains('\n'))
				return (false, "Please enter the document name on one line.");

			try
			{
				lock (_fileLock)
				{
					List<DocumentRecord> documents = ReadCSV();
					DocumentRecord? match = documents.FirstOrDefault(d => d.Path == relativePath);
					if (match == null)
						return (false, "Error: Document not found.");

					match.Name = newName.Trim();
					WriteCSV(documents);
					return (true, $"Renamed document to \"{match.Name}\".");
				}
			}
			catch (Exception ex)
			{
				_logger.LogError(ex, "Failed to rename document at path {Path}.", relativePath);
				return (false, "Error: Unable to rename document.");
			}
		}

		// Delete the document and update the CSV
		public (bool Success, string Message) DeleteDocument(string relativePath)
		{
			if (string.IsNullOrWhiteSpace(relativePath))
				return (false, "Error: Document not found.");

			try
			{
				// Make sure path stays inside Docs folder
				string normalizedRelative = relativePath.Trim().Replace('/', '\\');
				string fullPath = Path.GetFullPath(Path.Combine(_rootPath, normalizedRelative));

				if (!IsPathInsideDirectory(fullPath, _docsRootPath))
					return (false, "Error: Document not found.");

				string deletedName;

				// Remove entry from CSV and delete file from disk
				lock (_fileLock)
				{
					List<DocumentRecord> documents = ReadCSV();
					DocumentRecord? match = documents.FirstOrDefault(d =>
						string.Equals(d.Path.Replace('/', '\\'), normalizedRelative, StringComparison.OrdinalIgnoreCase));

					if (match == null)
						return (false, "Error: Document not found.");

					deletedName = match.Name;
					WriteCSV(documents.Where(document => document != match).ToList());

					// Restore the list if the PDF is locked or cannot be deleted
					try
					{
						File.Delete(fullPath);
					}
					catch
					{
						WriteCSV(documents);
						throw;
					}
				}

				return (true, $"Deleted \"{deletedName}\".");
			}
			catch (Exception ex)
			{
				_logger.LogError(ex, "Failed to delete document at path {Path}.", relativePath);
				return (false, "Error: Unable to delete document.");
			}
		}

		// Read the CSV while holding _fileLock
		private List<DocumentRecord> ReadCSV()
		{
			List<DocumentRecord> documents = new List<DocumentRecord>();

			if (!File.Exists(_csvPath))
				return documents;

			// Skip the header and any blank rows
			string[] lines = File.ReadAllLines(_csvPath);
			for (int i = 1; i < lines.Length; i++)
			{
				if (string.IsNullOrWhiteSpace(lines[i]))
					continue;

				List<string> fields = ParseCsvLine(lines[i]);
				if (fields.Count < 3)
					continue;

				documents.Add(new DocumentRecord
				{
					Name = fields[0].Trim(),
					Path = fields[1].Trim(),
					Category = fields[2].Trim()
				});
			}

			return documents;
		}

		// Write the CSV while holding _fileLock
		private void WriteCSV(List<DocumentRecord> documents)
		{
			// Start with the column names
			List<string> lines = new List<string> { CSV_HEADER };

			foreach (DocumentRecord doc in documents)
			{
				string row = string.Join(",",
					EscapeCsvField(doc.Name),
					EscapeCsvField(doc.Path),
					EscapeCsvField(doc.Category));
				lines.Add(row);
			}

			File.WriteAllLines(_csvPath, lines);
		}

		// Check for %PDF- header bytes
		private static async Task<bool> HasPdfHeaderAsync(IFormFile file)
		{
			byte[] buffer = new byte[PDF_MAGIC_BYTES.Length];
			await using Stream stream = file.OpenReadStream();
			int bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length);

			if (bytesRead < PDF_MAGIC_BYTES.Length)
				return false;

			for (int i = 0; i < PDF_MAGIC_BYTES.Length; i++)
			{
				if (buffer[i] != PDF_MAGIC_BYTES[i])
					return false;
			}

			return true;
		}

		// Map category name to its subfolder under Docs
		private static string GetCategorySubfolder(string category)
		{
			if (string.Equals(category, "Supporting Documents", StringComparison.OrdinalIgnoreCase))
				return "SD";

			if (string.Equals(category, "Signatures", StringComparison.OrdinalIgnoreCase))
				return "SIG";

			char[] invalidChars = Path.GetInvalidFileNameChars();
			string cleaned = new string(category.Where(c => !invalidChars.Contains(c)).ToArray()).Trim();
			cleaned = cleaned.Trim('.');

			return string.IsNullOrWhiteSpace(cleaned) ? "Other" : cleaned;
		}

		// Remove invalid characters from the file name
		private static string SanitizeFileName(string fileName)
		{
			string baseName = Path.GetFileNameWithoutExtension(Path.GetFileName(fileName));
			char[] invalidChars = Path.GetInvalidFileNameChars();
			string cleaned = new string(baseName.Where(c => !invalidChars.Contains(c)).ToArray()).Trim();

			if (string.IsNullOrWhiteSpace(cleaned))
				cleaned = "Document";

			return cleaned + PDF_EXTENSION;
		}

		// Append -1, -2, etc. if the filename already exists
		private static string GetUniqueFilePath(string folderPath, string fileName)
		{
			string candidate = Path.Combine(folderPath, fileName);
			if (!File.Exists(candidate))
				return candidate;

			string baseName = Path.GetFileNameWithoutExtension(fileName);
			string extension = Path.GetExtension(fileName);
			int counter = 1;

			while (File.Exists(candidate))
			{
				candidate = Path.Combine(folderPath, $"{baseName}-{counter}{extension}");
				counter++;
			}

			return candidate;
		}

		// Check that the file stays inside the folder
		private static bool IsPathInsideDirectory(string fullPath, string directoryPath)
		{
			string normalizedDir = directoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
				+ Path.DirectorySeparatorChar;
			return fullPath.StartsWith(normalizedDir, StringComparison.OrdinalIgnoreCase);
		}

		// Parse CSV row with support for quoted fields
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

		// Quote fields that contain commas, quotes or line breaks
		private static string EscapeCsvField(string value)
		{
			if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
				return "\"" + value.Replace("\"", "\"\"") + "\"";

			return value;
		}
	}
}
