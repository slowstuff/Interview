// Clear the selection on close, including Escape
function resetUploadForm() {
	var form = document.getElementById("upload_form");
	if (form) {
		form.reset();
		hideCategoryCheck();
		form.elements.UploadFiles.setCustomValidity("");
		form.elements.Category.setCustomValidity("");
		updateNameFieldState();
	}
}

// Fill in the document name for a single PDF
function updateNameFieldState() {
	var fileInput = document.getElementById("upload_file");
	var nameInput = document.getElementById("document_name");
	var nameHint = document.getElementById("name_field_hint");
	if (!fileInput || !nameInput || !nameHint) {
		return;
	}

	var files = fileInput.files;
	nameInput.disabled = files.length !== 1;
	nameInput.value = files.length === 1 ? files[0].name.replace(/\.pdf$/i, "") : "";
	nameInput.placeholder = files.length > 1 ? "Multiple PDFs selected" : "Select a PDF first";
	nameHint.hidden = files.length < 2;
}

// Show the field name for a missing category
function checkCategory() {
	this.setCustomValidity(this.value.trim() ? "" : "Please select a category.");
}

// Show file errors next to the PDF picker
function checkFiles() {
	this.setCustomValidity("");
	if (!this.files.length) {
		this.setCustomValidity("Please select a PDF file.");
		return;
	}

	var totalBytes = 0;
	for (var i = 0; i < this.files.length; i++) {
		var file = this.files[i];
		totalBytes += file.size;
		var name = '"' + file.name + '"';
		if (!file.name.toLowerCase().endsWith(".pdf")) {
			this.setCustomValidity(name + " is not a PDF. Please select a PDF file.");
			return;
		}
	}

	if (totalBytes > Number(this.dataset.maxBytes)) {
		this.setCustomValidity("Please select no more than 100 MB of files at a time.");
	}
}

// Check the category before uploading
function validateUploadForm(event) {
	// Use the spelling from the list for existing categories
	var category = document.getElementById("document_category");
	category.value = category.value.trim();
	if (!category.value) {
		event.preventDefault();
		category.reportValidity();
		return;
	}

	var options = category.list.options;
	for (var i = 0; i < options.length; i++) {
		if (options[i].value.toLowerCase() === category.value.toLowerCase()) {
			category.value = options[i].value;
			return;
		}
	}

	// Ask inside the upload form so the selected files stay in place
	var name = document.getElementById("new_category");
	var check = document.getElementById("category_check");
	if (event.submitter === document.getElementById("upload_btn") &&
		!check.hidden && name.textContent === category.value && check.dataset.confirmed === "yes")
		return;

	event.preventDefault();
	name.textContent = category.value;
	check.hidden = false;
	document.getElementById("upload_btn").hidden = true;
	document.getElementById("edit_category").focus();
}

function hideCategoryCheck() {
	document.getElementById("category_check").hidden = true;
	document.getElementById("upload_btn").hidden = false;
}

// Remember closed categories in this tab, even if the list changes order
function setupCategory(button) {
	var panel = document.getElementById(button.getAttribute("aria-controls"));
	var key = "documents.closed." + button.textContent.trim();

	try {
		if (sessionStorage.getItem(key)) {
			panel.classList.remove("show");
			button.classList.add("collapsed");
			button.setAttribute("aria-expanded", "false");
		}
	} catch {
		// Leave the accordion usable if browser storage is disabled
		return;
	}

	function saveCategory(event) {
		try {
			if (event.type === "hide.bs.collapse")
				sessionStorage.setItem(key, "1");
			else
				sessionStorage.removeItem(key);
		} catch {
			// Storage may be full or blocked
		}
	}

	panel.addEventListener("hide.bs.collapse", saveCategory);
	panel.addEventListener("show.bs.collapse", saveCategory);
}

// Wire up modal and form events on page load
document.addEventListener("DOMContentLoaded", function () {
	document.querySelectorAll(".accordion-button").forEach(setupCategory);

	var modal = document.getElementById("upload_modal");
	var fileInput = document.getElementById("upload_file");
	var uploadForm = document.getElementById("upload_form");

	// Only the confirmation window can submit a delete
	document.getElementById("delete_modal").addEventListener("show.bs.modal", function (event) {
		var row = event.relatedTarget.closest("[data-doc-path]");
		document.getElementById("delete_name").textContent = row.dataset.docName;
		document.getElementById("delete_path").value = row.dataset.docPath;
	});

	// Load the selected document and highlight its name
	var renameModal = document.getElementById("rename_modal");
	var renameName = document.getElementById("rename_name");
	renameModal.addEventListener("show.bs.modal", function (event) {
		var row = event.relatedTarget.closest("[data-doc-path]");
		document.getElementById("rename_path").value = row.dataset.docPath;
		renameName.value = row.dataset.docName;
		renameName.setCustomValidity("");
	});
	renameModal.addEventListener("shown.bs.modal", function () {
		renameName.focus();
		renameName.select();
	});
	renameName.addEventListener("input", function () {
		this.setCustomValidity(this.value.trim() ? "" : "Please enter a document name.");
	});

	modal.addEventListener("hidden.bs.modal", resetUploadForm);
	if (fileInput) {
		fileInput.addEventListener("invalid", checkFiles);
		fileInput.addEventListener("change", checkFiles);
		fileInput.addEventListener("change", updateNameFieldState);
	}
	if (uploadForm) {
		var category = uploadForm.elements.Category;
		category.addEventListener("input", hideCategoryCheck);
		document.getElementById("edit_category").addEventListener("click", function () {
			hideCategoryCheck();
			category.focus();
			category.select();
		});
		document.getElementById("create_category").addEventListener("click", function () {
			var check = document.getElementById("category_check");
			check.dataset.confirmed = "yes";
			uploadForm.requestSubmit(document.getElementById("upload_btn"));
			delete check.dataset.confirmed;
		});
		category.addEventListener("invalid", checkCategory);
		category.addEventListener("input", checkCategory);
		uploadForm.addEventListener("submit", validateUploadForm);
	}
});
