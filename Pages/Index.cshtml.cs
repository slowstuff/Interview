using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Interview.Pages
{
	// Allow room for form fields and multipart headers
	[RequestSizeLimit(DocumentService.MAX_BATCH_BYTES + 1024 * 1024)]
	public class IndexModel : PageModel
	{
		private readonly DocumentService _documentService;

		// Set up the document service
		public IndexModel(DocumentService documentService)
		{
			_documentService = documentService;
		}

		public Dictionary<string, List<DocumentRecord>> GroupedDocuments { get; private set; } =
			new Dictionary<string, List<DocumentRecord>>();

		public int TotalDocumentCount { get; private set; }
		public List<string> Categories { get; private set; } = new List<string>();

		[BindProperty]
		public string? DocumentName { get; set; }

		[BindProperty]
		public string Category { get; set; } = string.Empty;

		[BindProperty]
		public List<IFormFile> UploadFiles { get; set; } = new List<IFormFile>();

		[TempData]
		public string? StatusMessage { get; set; }

		[TempData]
		public bool IsError { get; set; }

		// Load the page
		public void OnGet()
		{
			LoadPageData();
		}

		// Upload the selected files
		public async Task<IActionResult> OnPostUploadAsync()
		{
			(bool success, string message) = await _documentService.UploadDocumentsAsync(
				DocumentName,
				Category,
				UploadFiles);

			// Show the result after the page reloads
			StatusMessage = message;
			IsError = !success;

			return RedirectToPage();
		}

		// Update the display name
		public IActionResult OnPostRename(string documentPath, string newName)
		{
			(bool success, string message) = _documentService.RenameDocument(documentPath, newName);
			StatusMessage = message;
			IsError = !success;
			return RedirectToPage();
		}

		// Delete the selected document
		public IActionResult OnPostDelete(string documentPath)
		{
			(bool success, string message) = _documentService.DeleteDocument(documentPath);

			// Show the result after the page reloads
			StatusMessage = message;
			IsError = !success;

			return RedirectToPage();
		}

		// Get the documents and categories
		private void LoadPageData()
		{
			List<DocumentRecord> documents = _documentService.GetDocuments();
			TotalDocumentCount = documents.Count;
			Categories = _documentService.GetCategories(documents);

			// Use Uncategorized for blank categories
			foreach (DocumentRecord document in documents)
			{
				if (string.IsNullOrWhiteSpace(document.Category))
					document.Category = "Uncategorized";
			}

			// List the categories alphabetically
			GroupedDocuments.Clear();
			foreach (IGrouping<string, DocumentRecord> group in documents.GroupBy(d => d.Category).OrderBy(g => g.Key))
			{
				GroupedDocuments.Add(group.Key, group.ToList());
			}
		}
	}
}
