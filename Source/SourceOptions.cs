using System.ComponentModel.DataAnnotations;

namespace OviEtrend;

/// <summary>
/// Configuration for the authenticated menu source (etkeztetes.diminfo.hu).
/// </summary>
public class SourceOptions
{
    /// <summary>Base URL of the portal, e.g. https://etkeztetes.diminfo.hu/</summary>
    [Required]
    public string BaseUrl { get; set; } = "https://etkeztetes.diminfo.hu/";

    /// <summary>Login e-mail (used with <see cref="Password"/> against includes/logging_in.php).</summary>
    [Required]
    public string Username { get; set; } = "";

    /// <summary>Login password.</summary>
    [Required]
    public string Password { get; set; } = "";

    /// <summary>
    /// sort_name of the document listing on info.php where the menu PDFs are listed
    /// ("Óvodai étlap, ételsor" = 5É1Ó).
    /// </summary>
    [Required]
    public string SortName { get; set; } = "5É1Ó";

    /// <summary>
    /// Substring the listing row's megjelenitendo_nev must contain to be selected,
    /// e.g. "HUNGAST" for "2026. december havi étlap – HUNGAST".
    /// </summary>
    [Required]
    public string MenuNameContains { get; set; } = "HUNGAST";

    /// <summary>
    /// Folder the downloaded PDFs are cached in. The menu is published once a month, so a
    /// file already present for the current month's document name short-circuits both the
    /// login and the download. Relative paths resolve against the working directory.
    /// </summary>
    [Required]
    public string CacheDirectory { get; set; } = "pdf";
}