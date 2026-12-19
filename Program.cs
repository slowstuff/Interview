using Microsoft.Extensions.FileProviders;

namespace Interview
{
	public class Program
	{
		public static void Main(string[] args)
		{
			// Configure web app and register services
			WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
			builder.Services.AddRazorPages();
			builder.Services.AddSingleton<DocumentService>();

			WebApplication app = builder.Build();

			// Friendly error page outside development
			if (!app.Environment.IsDevelopment())
			{
				app.UseExceptionHandler("/Error");
			}

			// Serve wwwroot assets (CSS, JS)
			app.UseStaticFiles();

			// Serve PDF documents from the repo Docs folder
			string docsPath = Path.Combine(app.Environment.ContentRootPath, DocumentService.DOCS_FOLDER);
			Directory.CreateDirectory(docsPath);

			app.UseStaticFiles(new StaticFileOptions
			{
				FileProvider = new PhysicalFileProvider(docsPath),
				RequestPath = "/" + DocumentService.DOCS_FOLDER,
				OnPrepareResponse = ctx =>
				{
					// Tell the browser to display PDFs inline instead of downloading
					if (ctx.File.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
					{
						ctx.Context.Response.Headers["Content-Type"] = "application/pdf";
						ctx.Context.Response.Headers["Content-Disposition"] = "inline";
					}
				}
			});

			app.UseRouting();
			app.MapRazorPages();

			app.Run();
		}
	}
}
