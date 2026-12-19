using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Interview.Pages
{
	public class IndexModel : PageModel
	{
		private readonly DocumentService _documentService;

		public IndexModel(DocumentService documentService)
		{
			_documentService = documentService;
		}

		public Dictionary<string, List<DocumentRecord>> GroupedDocuments { get; private set; } =
			new Dictionary<string, List<DocumentRecord>>();

		public int TotalDocumentCount { get; private set; }
		public void OnGet()
		{
			LoadPageData();
		}

		private void LoadPageData()
		{
			List<DocumentRecord> documents = _documentService.GetDocuments();
			TotalDocumentCount = documents.Count;
			

			// Group documents alphabetically by category
			GroupedDocuments = documents
				.GroupBy(d => string.IsNullOrWhiteSpace(d.Category) ? "Uncategorized" : d.Category.Trim())
				.OrderBy(g => g.Key)
				.ToDictionary(g => g.Key, g => g.ToList());
		}
	}
}
