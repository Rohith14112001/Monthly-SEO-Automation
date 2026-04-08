using Microsoft.Extensions.Configuration;
using System.Text.Json;
using System.Text;
using System.Diagnostics;
using System.Xml.Linq;
using System.Collections.Concurrent;
using System.Net.Http.Headers;
using Microsoft.VisualBasic.FileIO;
using System.Text.RegularExpressions;
using System.IO.Compression;
using System.Net;
using System.Net.Mail;
using System;
using System.IO;
using System.Net.Http;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

// Devsite: SEO Automation tool
// Purpose: Performs scheduled SEO crawls for Static and Dev sites using Screaming Frog,
//          collects results, transforms Screaming Frog outputs into DB-friendly CSVs,
//          zips outputs and optionally emails the result. Comments added for developer site.

// All Use Cases
// | Command                | Product      | Frequency |
// | ---------------------- | ------------ | --------- |
// | *(no args)*            | boldsign     | daily     |
// | `boldsign daily`       | boldsign     | daily     |
// | `boldsign weekly`      | boldsign     | weekly    |

//changed Dev site run functionality

// Default values
string defaultRunFrequency = "daily";
string defaultProductKey = "boldsign";

// Appsettings files
string boldSignAppSettingsFile = "appsettings-boldsign.json";
// string boldReportsAppSettingsFile = "appsettings-boldreports.json";

// LogFile
string logFilePath = Path.Combine(Directory.GetCurrentDirectory(), "seo-automation.log");
File.WriteAllText(logFilePath, string.Empty); // Clear existing log file

// const string GitToken = "";       
const string FileName = "OptimizedConfig.seospiderconfig";
const string RelativePath = "content"; // matches your search logic

    // URL format using raw endpoint
const string FileUrl = "https://storage.googleapis.com/website-static.boldsign.com/OptimizedConfig.seospiderconfig";


// Product selection
string selectedProductKey = args.Length > 0
    ? args[0].ToLowerInvariant()
    : defaultProductKey;

string selectedAppSettingsFile =
    selectedProductKey == "boldsign" ? boldSignAppSettingsFile :
    // selectedProductKey == "boldreports" ? boldReportsAppSettingsFile :
    boldSignAppSettingsFile;

Log(args.Length > 0 ? $"Product: {selectedProductKey}": $"Default Product: {selectedProductKey}", 2);

// Run frequency selection
string selectedRunFrequency = args.Length > 1
    ? args[1].ToLowerInvariant()
    : defaultRunFrequency;

selectedRunFrequency =
    selectedRunFrequency == "daily" || selectedRunFrequency == "weekly" || selectedRunFrequency == "monthly"
        ? selectedRunFrequency
        : defaultRunFrequency;

Log(args.Length > 1 ? $"Run Frequency: {selectedRunFrequency}" : $"Default Run Frequency: {selectedRunFrequency}", 1);

// Load Appsetting Json
var configPath = Path.Combine(AppContext.BaseDirectory, selectedAppSettingsFile);
Console.WriteLine(configPath);

if (!File.Exists(configPath))
{
    Console.Error.WriteLine($"Config file not found: {configPath}");
    Environment.Exit(1);
}

var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile(selectedAppSettingsFile, optional: false, reloadOnChange: false)
    .Build();

Log("CI Machine Build Details Extract Started", 2);

// Build Number
string buildIdStr = Environment.GetEnvironmentVariable("BUILD_NUMBER");
int buildId = int.TryParse(buildIdStr, out int id) ? id : 0;

// Build URL
string buildUrl =
    !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BUILD_URL"))
        ? Environment.GetEnvironmentVariable("BUILD_URL")
        : config["Build:BaseUrl"];

// Build Run Time
string buildRunTime =
    !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BUILD_TIMESTAMP"))
        ? Environment.GetEnvironmentVariable("BUILD_TIMESTAMP")
        : DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

// Build Job Name
string buildJobName =
    !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("JOB_NAME"))
        ? Environment.GetEnvironmentVariable("JOB_NAME")
        : config["Build:JobName"];

Log($"Build Number: {buildId}");
Log($"Build URL: {buildUrl}");
Log($"Build Run Time: {buildRunTime}");
Log($"Build Job Name: {buildJobName}");

Log("CI Machine Build Details Extract Completed", 2);

// Timestamp
string executionTimestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");

// Base output folders
string outputDir = Path.Combine(Directory.GetCurrentDirectory(), config["Output:Root"]);
string outputSeoDir = Path.Combine(outputDir, $"{config["Output:SeoDir"]}_{executionTimestamp}");
string outputSeoZip = Path.Combine(outputDir, $"{config["Output:SeoDir"]}_{executionTimestamp}.zip");

// Static site – directories and files
string staticDir = Path.Combine(outputSeoDir, $"{config["Output:StaticSite:Dir"]}_{executionTimestamp}");
string staticUrlsTxt = Path.Combine(staticDir, config["Output:StaticSite:UrlsTxt"]);
string staticSfDir = Path.Combine(staticDir, config["Output:StaticSite:SfDir"]);
string staticSeoScoreCsv = Path.Combine(staticDir, config["Output:StaticSite:SeoScoreCsv"]);
// string staticSfIssuesDir = Path.Combine("samples", "BS_Static_Site_20251222_073758", "BS_Static_Site_ScreamingFrog_Output", config["Output:ScreamingFrog:IssuesDir"]);
// string staticSfIssuesOverviewCsv = Path.Combine("samples", "BS_Static_Site_20251222_073758", "BS_Static_Site_ScreamingFrog_Output", config["Output:ScreamingFrog:IssuesDir"], config["Output:ScreamingFrog:IssuesOverviewCsv"]);
// string staticSfCrawlOverviewCsv = Path.Combine("samples", "BS_Static_Site_20251222_073758", "BS_Static_Site_ScreamingFrog_Output", config["Output:ScreamingFrog:CrawlOverviewCsv"]);
string staticSfIssuesDir = Path.Combine(staticSfDir, config["Output:ScreamingFrog:IssuesDir"]);
string staticSfIssuesOverviewCsv = Path.Combine(staticSfIssuesDir, config["Output:ScreamingFrog:IssuesOverviewCsv"]);
string staticSfCrawlOverviewCsv = Path.Combine(staticSfDir, config["Output:ScreamingFrog:CrawlOverviewCsv"]);

string staticPagesWithJavascriptIssuesCsv = Path.Combine(staticSfDir, config["Output:ScreamingFrog:PagesWithJavascriptIssuesCsv"]);

// Developers site – directories and files
string DevDir = Path.Combine(outputSeoDir, $"{config["Output:DevSite:Dir"]}_{executionTimestamp}");
string DevUrlsTxt = Path.Combine(DevDir, config["Output:DevSite:UrlsTxt"]);
string DevSfDir = Path.Combine(DevDir, config["Output:DevSite:SfDir"]);
// string DevSfIssuesDir = Path.Combine("samples", "BS_Dev_Site_20251222_073758", "BS_Dev_Site_ScreamingFrog_Output", config["Output:ScreamingFrog:IssuesDir"]);
// string DevSfIssuesOverviewCsv = Path.Combine("samples", "BS_Dev_Site_20251222_073758", "BS_Dev_Site_ScreamingFrog_Output", config["Output:ScreamingFrog:IssuesDir"], config["Output:ScreamingFrog:IssuesOverviewCsv"]);
// string DevSfCrawlOverviewCsv = Path.Combine("samples", "BS_Dev_Site_20251222_073758", "BS_Dev_Site_ScreamingFrog_Output", config["Output:ScreamingFrog:CrawlOverviewCsv"]);
string DevSfIssuesDir = Path.Combine(DevSfDir, config["Output:ScreamingFrog:IssuesDir"]);
string DevSfIssuesOverviewCsv = Path.Combine(DevSfIssuesDir, config["Output:ScreamingFrog:IssuesOverviewCsv"]);
string DevSfCrawlOverviewCsv = Path.Combine(DevSfDir, config["Output:ScreamingFrog:CrawlOverviewCsv"]);

string DevSfPagesWithJavascriptIssuesCsv = Path.Combine(DevSfDir, config["Output:ScreamingFrog:PagesWithJavascriptIssuesCsv"]);

// DB Logs - directories and files
string dbDir = Path.Combine(outputSeoDir, $"{config["Output:Database:Dir"]}_{executionTimestamp}");
string dbJenkinsCsv = Path.Combine(dbDir, config["Output:Database:JenkinsCsv"]);
// string dbSiteReportsCsv = Path.Combine(dbDir, config["Output:Database:SiteReportsCsv"]);
string dbSeoScoreCsv = Path.Combine(dbDir, config["Output:Database:SeoScoreCsv"]);
string dbStaticIssuesOverviewCsv = Path.Combine(dbDir, config["Output:Database:StaticIssuesOverviewCsv"]);
string dbDevIssuesOverviewCsv = Path.Combine(dbDir, config["Output:Database:DevIssuesOverviewCsv"]);
string dbStaticCrawlOverviewCsv = Path.Combine(dbDir, config["Output:Database:StaticCrawlOverviewCsv"]);
string dbStaticPagesWithJavascriptIssuesCsv = Path.Combine(dbDir, config["Output:Database:StaticPagesWithJavascriptIssuesCsv"]);
string dbDevPagesWithJavascriptIssuesCsv = Path.Combine(dbDir, config["Output:Database:DevPagesWithJavascriptIssuesCsv"]);
// (revert) no combined DB CSV for JS issues
string dbDevCrawlOverviewCsv = Path.Combine(dbDir, config["Output:Database:DevCrawlOverviewCsv"]);
string dbStaticFinalIssuesAddressCsv = Path.Combine(dbDir, config["Output:Database:StaticFinalIssuesAddressCsv"]);
string dbDevFinalIssuesAddressCsv = Path.Combine(dbDir, config["Output:Database:DevFinalIssuesAddressCsv"]);

// Build Number Replacing in DB Logs File
dbStaticIssuesOverviewCsv = dbStaticIssuesOverviewCsv.Replace("{buildId}", buildId.ToString());
dbDevIssuesOverviewCsv = dbDevIssuesOverviewCsv.Replace("{buildId}", buildId.ToString());
dbStaticCrawlOverviewCsv = dbStaticCrawlOverviewCsv.Replace("{buildId}", buildId.ToString());
dbDevCrawlOverviewCsv = dbDevCrawlOverviewCsv.Replace("{buildId}", buildId.ToString());
dbStaticFinalIssuesAddressCsv = dbStaticFinalIssuesAddressCsv.Replace("{buildId}", buildId.ToString());
dbDevFinalIssuesAddressCsv = dbDevFinalIssuesAddressCsv.Replace("{buildId}", buildId.ToString());
// Replace buildId placeholder for PagesWithJavascriptIssues DB filenames
dbStaticPagesWithJavascriptIssuesCsv = dbStaticPagesWithJavascriptIssuesCsv.Replace("{buildId}", buildId.ToString());
dbDevPagesWithJavascriptIssuesCsv = dbDevPagesWithJavascriptIssuesCsv.Replace("{buildId}", buildId.ToString());

// ScreamingFrog - Exe
string screamingFrogExe = config["ScreamingFrog:Exe"];

// SEO spider aggregated results
List<Dictionary<string, object>> seoSpiderResults = new();
// Collected JS issues CSVs for monthly runs
List<string> staticJsIssueFiles = new();
List<string> devJsIssueFiles = new();

// Execute
try
{   
    Log("SEO Automation Started", 2);

    Log("Output Directories Creation Started", 2);
    RunOutputDirCreation();
    Log("Output Directories Creation Completed");

    Log("Static Site Process Started", 2);
    await RunStaticSiteSeoAnalysis();
    Log("Static Site Process Completed");
    
    // Dev Site run disabled for static-only execution
    // Log("Dev Site Process Started", 2);
    // await RunDevSiteSeoAnalysis();
    // Log("Dev Site Process Completed");

    Log("DB Jenkins Info CSV Creation Started", 2);
    await GenerateDbJenkinsInfoCsv();
    Log("DB Jenkins Info CSV Creation Completed");

    Log("DB Site Report CSV Creation Started", 2);
    await GenerateDbSiteReportCsv();
    Log("DB Site Report CSV Creation Completed");

    Log("DB SEO Result CSV Creation Started", 2);
    await GenerateDbSeoResultCsv();
    Log("DB SEO Result CSV Creation Completed");

    Log("DB Issues Overview CSV Creation Started", 2);
    await GenerateDbIssuesOverViewCsv(staticSfIssuesOverviewCsv, dbStaticIssuesOverviewCsv);
    // Dev site issues overview generation disabled for static-only runs
    // await GenerateDbIssuesOverViewCsv(DevSfIssuesOverviewCsv, dbDevIssuesOverviewCsv);
    Log("DB Issues Overview CSV Creation Completed");
    
    Log("DB Crawl Overview CSV Creation Started", 2);
    await GenerateDbCrawlOverviewCsv(staticSfCrawlOverviewCsv, dbStaticCrawlOverviewCsv);
        // Dev site crawl overview generation disabled for static-only runs
        // await GenerateDbCrawlOverviewCsv(DevSfCrawlOverviewCsv, dbDevCrawlOverviewCsv);
    Log("DB Crawl Overview CSV Creation Completed");

    if (selectedRunFrequency == "monthly")
    {
        // Combine per-batch pages-with-javascript CSVs into single DB CSVs
        string monthlyStaticFileName = config["Output:Database:MonthlyStaticPagesWithJavascriptIssuesCsv"];
        string monthlyDevFileName = config["Output:Database:MonthlyDevPagesWithJavascriptIssuesCsv"];

        string targetStaticDbCsv = !string.IsNullOrWhiteSpace(monthlyStaticFileName)
            ? Path.Combine(dbDir, monthlyStaticFileName)
            : dbStaticPagesWithJavascriptIssuesCsv;

        string targetDevDbCsv = !string.IsNullOrWhiteSpace(monthlyDevFileName)
            ? Path.Combine(dbDir, monthlyDevFileName)
            : dbDevPagesWithJavascriptIssuesCsv;

        await CombinePagesWithJavascriptIssuesCsv(staticJsIssueFiles, targetStaticDbCsv);
        // Dev site monthly JS combine disabled for static-only runs
        // await CombinePagesWithJavascriptIssuesCsv(devJsIssueFiles, targetDevDbCsv);
    }
    else
    {
        await GenerateDbPagesWithJavascriptIssuesCsv(staticPagesWithJavascriptIssuesCsv, dbStaticPagesWithJavascriptIssuesCsv);
        // Dev site JS issues DB generation disabled for static-only runs
        // await GenerateDbPagesWithJavascriptIssuesCsv(DevSfPagesWithJavascriptIssuesCsv, dbDevPagesWithJavascriptIssuesCsv);
    }

    Log("DB Final Issues Address CSV Creation Started", 2);
    await GenerateDbFinalIssuesAddressCsv(staticSfIssuesDir, dbStaticFinalIssuesAddressCsv);
    // Dev site final issues address CSV generation disabled for static-only runs
    // await GenerateDbFinalIssuesAddressCsv(DevSfIssuesDir, dbDevFinalIssuesAddressCsv);
    Log("DB Final Issues Address CSV Creation Completed");

    Log("Summary Output Print Started", 2);
    SummaryOutput();
    Log("Summary Output Print Completed");

    // Log File Copy to Output
    CopyLogFile(logFilePath, outputSeoDir);

    Log("Output Folder Zip Process Started", 2);
    await ZipRunOutputFolder();
    Log("Output Folder Zip Completed");

    Log("Mail Send Process Started", 2);
    await SendSeoReportEmail();
    Log("Mail Send Process Completed");


    Log("SEO Automation Completed", 2);
    
    Environment.Exit(0);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Error: {ex}");
    Environment.Exit(1);
}

/// <summary>
/// Logs a message to the console with optional preceding empty lines
/// </summary>
void Log(string value, int newLineCount = 0)
{
    string prefix = newLineCount > 0
        ? new string('\n', newLineCount)
        : string.Empty;

    string message = $"{prefix}{value}";

    // Console output
    Console.WriteLine(message);

    // File output (preserve blank lines)
    File.AppendAllText(logFilePath, message + Environment.NewLine);
}

/// <summary>
/// Copy the logs file to output Folder
/// </summary>
void CopyLogFile(string sourceLogFilePath, string destinationDirectory)
{
    if (!File.Exists(sourceLogFilePath))
    {
        Console.Error.WriteLine($"Log file not found: {sourceLogFilePath}");
        return;
    }

    // Ensure destination directory exists
    Directory.CreateDirectory(destinationDirectory);

    // Resolve destination log file name from config
    string destinationLogFileName =
        config["Output:LogFile"].Replace("{executionTimestamp}", executionTimestamp);

    // Full destination path
    string destinationLogFilePath =
        Path.Combine(destinationDirectory, destinationLogFileName);

    // Copy and overwrite if already exists
    File.Copy(sourceLogFilePath, destinationLogFilePath, overwrite: true);

    Console.WriteLine($"Log file copied to: {destinationLogFilePath}");
}

/// <summary>
/// Ensures all required output directories exist, creating them if necessary
/// </summary>
void RunOutputDirCreation()
{
    var requiredDirectories = new List<string>
    {
        outputDir,
        outputSeoDir,
        staticDir,
        DevDir,
        dbDir
    };

    // For monthly runs ScreamingFrog outputs are created per-batch inside JS_batch_n folders.
    // Avoid creating the top-level ScreamingFrog output folders in that case (they would be empty).
    if (selectedRunFrequency != "monthly")
    {
        requiredDirectories.Add(staticSfDir);
        requiredDirectories.Add(DevSfDir);
    }

    // Iterate and create directories if they do not exist
    foreach (string dirPath in requiredDirectories)
    {
        bool isCreated = false;

        if (!Directory.Exists(dirPath))
        {
            Directory.CreateDirectory(dirPath);
            isCreated = true;
        }

        // Log directory creation status
        Log($"Directory {(isCreated ? "Created" : "already exists")} - {dirPath}");
    }
}

/// <summary>
/// Creates a zip archive of the SEO results output folder, replacing any existing zip
/// </summary>
async Task ZipRunOutputFolder()
{
    try
    {
        // Delete existing zip file if present
        if (File.Exists(outputSeoZip))
        {
            Log($"Existing zip found, deleting: {outputSeoZip}");
            File.Delete(outputSeoZip);
        }

        Log($"Creating zip from folder '{outputSeoDir}' -> '{outputSeoZip}'");

        // Create zip asynchronously
        await Task.Run(() =>
            ZipFile.CreateFromDirectory(
                outputSeoDir,
                outputSeoZip,
                CompressionLevel.Optimal,
                includeBaseDirectory: false
            )
        );

        Log("Zip created successfully.");
    }
    catch (Exception ex)
    {
        Log($"ZipRunOutputFolder Error: {ex.Message}");
    }
}

/// <summary>
/// Prints all collected SEO spider results to the console in formatted JSON
/// </summary>
void SummaryOutput()
{
    // Serialize and log each result from SEO spider results
    foreach (var seoResult in seoSpiderResults)
    {
        string json = JsonSerializer.Serialize(seoResult, new JsonSerializerOptions { WriteIndented = true });
        Log(json);
    }
}

/// <summary>
/// Executes SEO analysis for the Static Site using Screaming Frog, fetching URLs via API endpoints
/// </summary>
async Task RunStaticSiteSeoAnalysis()
{
    // Log start of Static Site SEO job
    Log("Static Site job started");

    try
    {
        // Retrieve all Static Site URLs from API
        List<string> staticSiteUrls = await GetStaticSiteUrls();
        int totalUrls = staticSiteUrls.Count;

        Log($"Static Site URLs collected count: {totalUrls}");

        // Write URLs to text file for Screaming Frog input
        Log($"Writing Static Site URLs to file: {staticUrlsTxt}");
        await File.WriteAllLinesAsync(staticUrlsTxt, staticSiteUrls);
        Log($"Static Site URLs successfully written in {staticUrlsTxt}");

        // Start Screaming Frog crawl(s)
        if (selectedRunFrequency == "monthly")
        {
            Log("Starting Monthly JS-only Screaming Frog batches for Static Site.");

            int batchSize = int.TryParse(config["Sites:StaticSite:Monthly:BatchSize"], out var bs) ? bs : 700;
            int batchCount = (int)Math.Ceiling(totalUrls / (double)batchSize);

            string batchPrefix = config["Sites:StaticSite:BatchPrefix"] ?? "JS_batch_";
            for (int i = 0; i < batchCount; i++)
            {
                var batchUrls = staticSiteUrls.Skip(i * batchSize).Take(batchSize).ToList();

                // Create JS_batch_n as parent and place ScreamingFrog output folder inside it
                string batchRoot = Path.Combine(staticDir, batchPrefix + (i + 1));
                Directory.CreateDirectory(batchRoot);

                string sfBatchDir = Path.Combine(batchRoot, config["Output:StaticSite:SfDir"]);
                Directory.CreateDirectory(sfBatchDir);

                string batchUrlsFile = Path.Combine(batchRoot, config["Output:StaticSite:UrlsTxt"]);
                await File.WriteAllLinesAsync(batchUrlsFile, batchUrls);

                var result = await screamingFrogPathTool(batchUrlsFile, sfBatchDir, config["Sites:StaticSite:Name"] ?? "", config["Sites:StaticSite:BaseUrl"] ?? "", batchUrls.Count);
                seoSpiderResults.Add(result);

                string pagesWithJs = Path.Combine(sfBatchDir, config["Output:ScreamingFrog:PagesWithJavascriptIssuesCsv"]);
                if (File.Exists(pagesWithJs)) staticJsIssueFiles.Add(pagesWithJs);
            }

            Log("Monthly Static Site JS batches completed.");
        }
        else
        {
            Log("Starting Screaming Frog crawl for Static Site.");
            var staticSiteSeoResult = await screamingFrogPathTool(
                staticUrlsTxt,
                staticSfDir,
                config["Sites:StaticSite:Name"] ?? "",
                config["Sites:StaticSite:BaseUrl"] ?? "",
                totalUrls
            );
            Log("Screaming Frog crawl for Static Site completed successfully.");

            // Store results in SEO spider results collection
            seoSpiderResults.Add(staticSiteSeoResult);

            // Log completion of Static Site job
            Log("Static Site job completed");
        }
    }
    catch (Exception ex)
    {
        // Log any errors during Static Site SEO analysis
        Log($"Static Site SEO analysis failed. Error details: {ex}");
    }
}

/// <summary>
/// Retrieves all unique URLs from the Static Site API endpoints, optionally filtering by daily or weekly run type,
/// and generates a CSV with SEO scores.
/// </summary>
async Task<List<string>> GetStaticSiteUrls()
{
    // Log start of Static Site URL extraction
    Log("Resolving Static Site API endpoints from configuration");
    // Determine API configuration path based on run type
    string apiConfigPath = selectedRunFrequency == "daily"
        ? "Sites:StaticSite:Daily:Apis"
        : selectedRunFrequency == "monthly"
            ? "Sites:StaticSite:Monthly:Apis"
            : "Sites:StaticSite:Weekly:Apis";

    Log($"Configuration path used: {apiConfigPath}");

    // Load API endpoints from configuration
    var apiEndpoints = config.GetSection(apiConfigPath).Get<string[]>() ?? Array.Empty<string>();
    if (apiEndpoints.Length == 0)
    {
        Log("No API endpoints found in configuration");
        return new List<string>();
    }

    Log($"API endpoints loaded from config: {apiEndpoints.Length}");

    // Initialize HTTP client with API key
    using var httpClient = new HttpClient();
    httpClient.DefaultRequestHeaders.Add("X-API-KEY", config["Sites:StaticSite:ApiKey"] ?? string.Empty);

    var fetchedPages = new List<(string Url, string SeoScore)>();

    Log("Initiating Static Site URL retrieval from API endpoints");

    // Fetch URLs from each API endpoint sequentially
    foreach (var apiUrl in apiEndpoints.Where(u => !string.IsNullOrWhiteSpace(u)))
    {
        try
        {
            Log($"Calling API endpoint: {apiUrl}");

            var response = await httpClient.GetAsync(apiUrl);

            if (!response.IsSuccessStatusCode)
            {
                Log($"- [0] Urls Fetched [{apiUrl}] (HTTP {response.StatusCode})");
                continue;
            }

            using var jsonDocument = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

            // Validate API response success
            if (!jsonDocument.RootElement.TryGetProperty("success", out var successProp) || !successProp.GetBoolean())
            {
                Log($"- [0] Urls Fetched [{apiUrl}] (API unsuccessful)");
                continue;
            }

            // Validate data array
            if (!jsonDocument.RootElement.TryGetProperty("data", out var dataArray) || dataArray.ValueKind != JsonValueKind.Array)
            {
                Log($"- [0] Urls Fetched [{apiUrl}] (Invalid data format)");
                continue;
            }

            // Extract URLs and SEO scores
            var pages = dataArray.EnumerateArray()
                                 .Where(item => item.TryGetProperty("url", out _))
                                 .Select(item =>
                                 {
                                     string pageUrl = item.GetProperty("url").GetString() ?? string.Empty;
                                     string seoScore = item.TryGetProperty("seo_score", out var score) ? score.ToString() : "0";
                                     return (Url: pageUrl, SeoScore: seoScore);
                                 })
                                 .Where(p => !string.IsNullOrWhiteSpace(p.Url))
                                 .ToList();

            fetchedPages.AddRange(pages);

            Log($"- [{pages.Count}] Urls Fetched [{apiUrl}]");
        }
        catch (Exception ex)
        {
            Log($"- [0] Urls Fetched [{apiUrl}] (Error: {ex.Message})");
        }
    }

    Log($"Total URLs fetched from APIs: {fetchedPages.Count}");

    if (fetchedPages.Count == 0)
    {
        Log("No URLs were retrieved from any Static Site API endpoints");
        return new List<string>();
    }

    // Remove duplicates and sort URLs
    var uniquePages = fetchedPages
        .GroupBy(p => p.Url, StringComparer.OrdinalIgnoreCase)
        .Select(g => g.First())
        .OrderBy(p => p.Url, StringComparer.OrdinalIgnoreCase)
        .ToList();

    // Log duplicates removed
    var duplicatePages = fetchedPages
        .GroupBy(p => p.Url, StringComparer.OrdinalIgnoreCase)
        .Where(g => g.Count() > 1)
        .SelectMany(g => g.Skip(1))
        .ToList();

    if (duplicatePages.Any())
    {
        Log($"Duplicate URLs removed ({duplicatePages.Count}):");
        foreach (var dup in duplicatePages)
        {
            Log($"  {dup.Url}");
        }
    }

    Log($"Unique Static Site URLs identified: {uniquePages.Count}");

    // Generate SEO score CSV
    Log($"Writing Static Site SEO score CSV: {staticSeoScoreCsv}");
    var csvBuilder = new StringBuilder().AppendLine("S.No,URL,SEO Score");

    for (int i = 0; i < uniquePages.Count; i++)
    {
        csvBuilder.AppendLine($"{i + 1},\"{uniquePages[i].Url}\",{uniquePages[i].SeoScore}");
    }

    await File.WriteAllTextAsync(staticSeoScoreCsv, csvBuilder.ToString());

    Log($"Static Site SEO score CSV written successfully - {staticSeoScoreCsv}");

    // Return list of unique URLs
    return uniquePages.Select(p => p.Url).ToList();
}

/// <summary>
/// Executes SEO analysis for the Dev Site using Screaming Frog, based on daily or weekly URLs
/// </summary>
async Task RunDevSiteSeoAnalysis()
{
    // Log start of Dev Site SEO analysis
    Log("Starting Dev Site SEO analysis.");

    try
    {
        // Fetch URLs depending on run type
        var DevSiteUrls = selectedRunFrequency == "daily"
            ? await GetDevSiteDailyUrls()
            : await GetDevSiteWeeklyUrls();

        int totalDevSiteUrls = DevSiteUrls?.Count ?? 0;

        // For monthly runs, split into JS batches of configured size
        if (selectedRunFrequency == "monthly")
        {
            Log($"Starting Monthly JS-only Screaming Frog batches for Dev Site. Total URLs: {totalDevSiteUrls}");
            int batchSize = int.TryParse(config["Sites:DevSite:Monthly:BatchSize"], out var bs) ? bs : 700;
            int batchCount = (int)Math.Ceiling(totalDevSiteUrls / (double)batchSize);

            string batchPrefix = config["Sites:DevSite:BatchPrefix"] ?? "JS_batch_";
            for (int i = 0; i < batchCount; i++)
            {
                var batchUrls = DevSiteUrls.Skip(i * batchSize).Take(batchSize).ToList();

                // Create JS_batch_n as parent and place ScreamingFrog output folder inside it
                string batchRoot = Path.Combine(DevDir, batchPrefix + (i + 1));
                Directory.CreateDirectory(batchRoot);

                string sfBatchDir = Path.Combine(batchRoot, config["Output:DevSite:SfDir"]);
                Directory.CreateDirectory(sfBatchDir);

                string batchUrlsFile = Path.Combine(batchRoot, config["Output:DevSite:UrlsTxt"]);
                await File.WriteAllLinesAsync(batchUrlsFile, batchUrls);

                var result = await screamingFrogPathTool(batchUrlsFile, sfBatchDir, config["Sites:DevSite:Name"], config["Sites:DevSite:BaseUrl"], batchUrls.Count);
                seoSpiderResults.Add(result);

                string pagesWithJs = Path.Combine(sfBatchDir, config["Output:ScreamingFrog:PagesWithJavascriptIssuesCsv"]);
                if (File.Exists(pagesWithJs)) devJsIssueFiles.Add(pagesWithJs);
            }

            Log("Monthly Dev Site JS batches completed.");
        }
        else
        {
            // Write URLs to text file for Screaming Frog input
            Log($"Writing {totalDevSiteUrls} Dev Site URLs to file.");
            await File.WriteAllLinesAsync(DevUrlsTxt, DevSiteUrls);
            Log($"Writing {totalDevSiteUrls} Dev Site URLs to file completed - {DevUrlsTxt}.");

            // Start Screaming Frog crawl
            Log("Starting Screaming Frog crawl for Dev Site.");
            var DevSiteSeoResult = await screamingFrogPathTool(
                DevUrlsTxt,
                DevSfDir,
                config["Sites:DevSite:Name"],
                config["Sites:DevSite:BaseUrl"],
                totalDevSiteUrls
            );
            Log("Screaming Frog crawl for Dev Site completed successfully.");

            // Store results in SEO spider results collection
            seoSpiderResults.Add(DevSiteSeoResult);

            // Log completion of analysis
            Log("Dev Site SEO analysis completed.");
        }
    }
    catch (Exception ex)
    {
        // Log any errors during SEO analysis
        Log($"Dev Site SEO analysis failed. Error details: {ex}");
    }
}

/// <summary>
/// Run Screaming Frog for JavaScript-only batches (Pages with JS Issues + Console Log Summary)
/// </summary>
async Task screamingFrogJsBatch(string urlsFile, string outputFolder, string platform, string domain, int totalUrls)
{
    await Task.Run(() =>
    {
        Log($"Starting JS-only Screaming Frog batch for: {domain}");

        try
        {
            if (!File.Exists(screamingFrogExe))
                throw new FileNotFoundException("Screaming Frog Exe not found", screamingFrogExe);

            string filePath = DownloadConfigFileAsync().GetAwaiter().GetResult();
            if (!File.Exists(filePath))
                throw new FileNotFoundException("SEO Spider config file not found next to tool", filePath);

            // JS-only exports
            string bulkExport = "\"JavaScript:Pages with JavaScript Issues\"";
            string saveReport = "\"Javascript:Javascript Console Log Summary\"";

            var arguments = $"--crawl-list \"{urlsFile}\" --config \"{filePath}\" --headless --save-crawl --output-folder \"{outputFolder}\" --bulk-export {bulkExport} --save-report {saveReport}";

            var psi = new ProcessStartInfo
            {
                FileName = screamingFrogExe,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var process = Process.Start(psi);
            if (process == null) { Log("Failed to start Screaming Frog JS batch."); return; }

            process.OutputDataReceived += (s, e) => { if (e.Data != null) Log(e.Data); };
            process.ErrorDataReceived += (s, e) => { if (e.Data != null) Console.Error.WriteLine(e.Data); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            process.WaitForExit();

            Log($"JS batch completed: {urlsFile}");
        }
        catch (Exception ex)
        {
            Log($"screamingFrogJsBatch Error: {ex.Message}");
        }
    });
}

// Note: JS-only batch runner removed in revert - function retained placeholder for backward compatibility

/// <summary>
/// Extracts all unique DevSite page URLs from daily Gitea commits within the configured last hours
/// </summary>
async Task<List<string>> GetDevSiteDailyUrls()
{
    // Read Gitea and DevSite configuration
    string giteaBaseUrl = config["Gitea:BaseUrl"] ?? "";
    string giteaToken = config["Gitea:Token"] ?? "";
    string DevDomain = config["Sites:DevSite:BaseUrl"]?.TrimEnd('/') ?? "";
    string repoOwner = config["Sites:DevSite:Daily:Gitea:RepoOwner"] ?? "";
    string branchName = config["Sites:DevSite:Daily:Gitea:RepoBranch"] ?? "";
    int lastHours = int.Parse(config["Sites:DevSite:Daily:Gitea:LastHours"] ?? "24");

    // Get list of daily repos from configuration
    var repoSections = config.GetSection("Sites:DevSite:Daily:Gitea:Repos").GetChildren()
                             .Select(r => r as IConfigurationSection)
                             .Where(r => r != null)
                             .ToList();

    // Initialize HTTP client with Gitea token
    using var httpClient = new HttpClient { BaseAddress = new Uri(giteaBaseUrl) };
    httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", giteaToken);

    // Thread-safe set for collecting unique URLs
    var finalUrlSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var currentUtc = DateTime.UtcNow;

    // Process each repository sequentially
    foreach (var repoSection in repoSections)
    {
        string repoName = repoSection["Name"] ?? "";
        string urlPrefix = repoSection["UrlPrefix"] ?? "";

        // Build Gitea commits API URL dynamically
        string commitsApiTemplate = config["Gitea:CommitsApi"] ?? "";
        string commitsApiUrl = commitsApiTemplate
            .Replace("{owner}", repoOwner)
            .Replace("{repo}", repoName)
            .Replace("{branch}", branchName);

        // Fetch commits from Gitea
        var response = await httpClient.GetAsync(commitsApiUrl);
        if (!response.IsSuccessStatusCode)
        {
            Log($"Gitea request failed for {repoName}. Status: {response.StatusCode}, URL: {commitsApiUrl}");
            continue; // skip this repo
        }

        // Parse JSON response
        var jsonContent = await response.Content.ReadAsStringAsync();
        var commits = JsonSerializer.Deserialize<JsonElement[]>(jsonContent);
        if (commits == null) continue;

        // Process each commit
        foreach (var commit in commits)
        {
            Console.WriteLine(commit);
            // ----- Filter commits by creation time -----
            if (!commit.TryGetProperty("created", out var createdProp) ||
                !DateTime.TryParse(createdProp.GetString(), out var commitCreatedTime))
                continue;

            if ((currentUtc - commitCreatedTime).TotalHours > lastHours)
                continue;

            // ----- Process files changed in commit -----
            if (!commit.TryGetProperty("files", out var filesProp) || filesProp.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var file in filesProp.EnumerateArray())
            {
                if (!file.TryGetProperty("filename", out var filenameProp))
                    continue;

                var filename = filenameProp.GetString();
                if (string.IsNullOrWhiteSpace(filename))
                    continue;

                // bool isDocsHomeRepo = repoName.Equals("docs-home", StringComparison.OrdinalIgnoreCase);

                // if (isDocsHomeRepo)
                // {
                //     // Special case: add root URL if config.json changed
                //     if (filename.EndsWith("config.json", StringComparison.OrdinalIgnoreCase))
                //         finalUrlSet.Add(DevDomain + "/");

                //     continue; // skip .md processing for docs-home
                // }

                // ----- Normal repos: process only .md files -----
                if (!filename.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                    continue;

                var finalUrl = BuildDevFinalUrl(filename, DevDomain, urlPrefix);
                if (!string.IsNullOrEmpty(finalUrl))
                    finalUrlSet.Add(finalUrl);
            }
        }
    }

    // Sort URLs alphabetically before returning
    var sortedUrls = finalUrlSet.ToList();
    sortedUrls.Sort(StringComparer.OrdinalIgnoreCase);
    return sortedUrls;
}

/// <summary>
/// Builds the final public URL for a DevSite file path, applying domain and optional prefix
/// </summary>
string BuildDevFinalUrl(string filePath, string DevDomain, string urlPrefix)
{
    // Remove "docs/" prefix if present
    var relativePath = filePath.StartsWith("docs/") ? filePath[5..] : filePath;

    // Remove filename extension: "index.md" or ".md"
    if (relativePath.EndsWith("index.md", StringComparison.OrdinalIgnoreCase))
        relativePath = relativePath[..^9]; // remove "index.md"
    else
        relativePath = relativePath[..^3]; // remove ".md"

    // Ensure URL ends with a slash
    if (!relativePath.EndsWith("/"))
        relativePath += "/";

    // Prepend optional URL prefix
    if (!string.IsNullOrWhiteSpace(urlPrefix))
        relativePath = $"{urlPrefix.TrimEnd('/')}/{relativePath}";

    // Combine with domain to form final URL
    return $"{DevDomain.TrimEnd('/')}/{relativePath}";
}

/// <summary>
/// Extracts all unique page URLs from the DevSite weekly sitemaps sequentially
/// </summary>
async Task<List<string>> GetDevSiteWeeklyUrls()
{
    Log("Starting DevSite URL extraction...");

    var sitemapUrls = config.GetSection(selectedRunFrequency == "monthly" ? "Sites:DevSite:Monthly:Sitemaps" : "Sites:DevSite:Weekly:Sitemaps")
                            .Get<List<string>>();

    var collectedUrls = new ConcurrentDictionary<string, byte>(
        StringComparer.OrdinalIgnoreCase);

    var handler = new HttpClientHandler
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
    };

    using var httpClient = new HttpClient(handler);

    foreach (var sitemap in sitemapUrls)
    {
        await ExtractSitemapUrls(httpClient, sitemap, collectedUrls, 0);
    }

    var uniqueUrls = collectedUrls.Keys
                                  .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                                  .ToList();

    Log($"Total unique URLs extracted: {uniqueUrls.Count}");
    Log("DevSite URL extraction complete.");

    return uniqueUrls;
}

/// <summary>
/// Recursively extracts all URLs from a sitemap or sitemap index and adds them to a thread-safe collection
/// </summary>
async Task ExtractSitemapUrls(
    HttpClient httpClient, 
    string sitemapUrl, 
    ConcurrentDictionary<string, byte> collectedUrls, 
    int depth)
{
    string indent = new string(' ', depth * 4);

    try
    {
        Log($"{indent}Fetching sitemap: {sitemapUrl}");

        // Download sitemap with automatic decompression
        var response = await httpClient.GetAsync(sitemapUrl);
        response.EnsureSuccessStatusCode();

        string xmlContent;

        // Read as decompressed stream
        using (var stream = await response.Content.ReadAsStreamAsync())
        using (var reader = new StreamReader(stream))
        {
            xmlContent = await reader.ReadToEndAsync();
        }

        // Parse the XML document
        var document = XDocument.Parse(xmlContent);

        XNamespace ns = document.Root?.Name.Namespace ?? 
                        "http://www.sitemaps.org/schemas/sitemap/0.9";

        // Check for nested sitemaps
        var childSitemaps = document.Descendants(ns + "sitemap")
                                    .Elements(ns + "loc")
                                    .Select(x => x.Value.Trim())
                                    .ToList();

        if (childSitemaps.Any())
        {
            foreach (var childSitemap in childSitemaps)
            {
                await ExtractSitemapUrls(httpClient, childSitemap, collectedUrls, depth + 1);
            }
        }
        else
        {
            // Extract URLs from <url><loc> tags
            var pageUrls = document.Descendants(ns + "url")
                                   .Elements(ns + "loc")
                                   .Select(x => x.Value.Trim())
                                   .ToList();

            foreach (var url in pageUrls)
            {
                collectedUrls.TryAdd(url, 0);
            }

            Log($"{indent}- [{pageUrls.Count}] URLs extracted from sitemap: {sitemapUrl}");
        }
    }
    catch (Exception ex)
    {
        Log($"{indent}Error processing sitemap '{sitemapUrl}': {ex.Message}");
    }
}

/// <summary>
/// Downloads the SEO Spider config file from configured remote URL (FileUrl).
/// Returns the local path to the downloaded config file.
/// </summary>
    static async Task<string> DownloadConfigFileAsync()
        {
        string baseDir = @"C:\configFile";//Environment.GetEnvironmentVariable("WORKSPACE");
        string contentDir = Path.Combine(baseDir, RelativePath);
        Directory.CreateDirectory(contentDir); // create if missing

        string destinationPath = Path.Combine(contentDir, FileName);

        using var httpClient = new HttpClient();
        // httpClient.DefaultRequestHeaders.Add("Authorization", $"token {GitToken}");

        Console.WriteLine("Downloading config from Gitea...");
        using var response = await httpClient.GetAsync(FileUrl);
        response.EnsureSuccessStatusCode();

        var bytes = await response.Content.ReadAsByteArrayAsync();
        await File.WriteAllBytesAsync(destinationPath, bytes);

        return destinationPath;
    }

/// <summary>
/// Executes Screaming Frog SEO Spider on a list of URLs and returns a dictionary with site crawl summary
/// </summary>
async Task<Dictionary<string, object>> screamingFrogPathTool( string urlsFile, string outputFolder, string platform, string domain, int totalUrls)
{
    return await Task.Run(() =>
    {
        // Log start of Screaming Frog crawl
        Log($"Screaming Frog started for: {domain}");

        // Compute relative output folder path for CI artifacts
        string relativeOutputPath = Path.GetRelativePath(Directory.GetCurrentDirectory(), outputFolder).Replace("\\", "/");
        string screamingFrogOutputFolder = Path.Combine(relativeOutputPath, config["Output:ScreamingFrog:IssuesDir"]) + "/";
        string zipFileUrl = buildUrl.TrimEnd('/') + "/artifact/" + screamingFrogOutputFolder.Replace("\\", "/");

        // Adjust output path for local execution (buildId = 0)
        if (buildId == 0)
        {
            zipFileUrl = Path.Combine(Directory.GetCurrentDirectory(), screamingFrogOutputFolder).Replace("\\", "/");
        }

        // Default result dictionary for fail or empty case
        var crawlResult = new Dictionary<string, object>
        {
            ["build_id"] = buildId,
            ["job_name"] = buildJobName,
            ["platform"] = platform,
            ["domain"] = domain,
            ["total_urls_evaluated"] = totalUrls,
            ["total_issues"] = 0,
            ["issue"] = 0,
            ["warning"] = 0,
            ["opportunity"] = 0,
            ["zip_file_url"] = zipFileUrl,
            ["run_datetime"] = buildRunTime,
        };

        try
        {
            // Verify Screaming Frog executable exists
            if (!File.Exists(screamingFrogExe))
                throw new FileNotFoundException("Screaming Frog Exe not found", screamingFrogExe);

            string filePath = DownloadConfigFileAsync().GetAwaiter().GetResult();
                    
            Console.WriteLine("File Path Directory" + filePath);

            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException("SEO Spider config file not found next to tool",
                            filePath
                        );
            }

            // Build arguments conditionally based on selectedRunFrequency
            string bulkExport;
            string saveReport;

            if (selectedRunFrequency == "daily")
            {
                bulkExport = "\"Issues:All\",\"JavaScript:Pages with JavaScript Issues\"";
                saveReport = "\"Crawl Overview\",\"Javascript:Javascript Console Log Summary\"";
            }
            else if (selectedRunFrequency == "monthly")
            {
                // Monthly: only JS pages + console log summary
                bulkExport = "\"JavaScript:Pages with JavaScript Issues\"";
                saveReport = "\"Javascript:Javascript Console Log Summary\"";
            }
            else
            {
                bulkExport = "\"Issues:All\"";
                saveReport = "\"Crawl Overview\"";
            }

            var arguments = $"--crawl-list \"{urlsFile}\" --config \"{filePath}\" --headless --save-crawl --output-folder \"{outputFolder}\" --bulk-export {bulkExport} --save-report {saveReport}";

            // Build command line arguments
           // var arguments = $"--crawl-list \"{urlsFile}\" --headless --save-crawl --output-folder \"{outputFolder}\" --bulk-export \"Issues:All\" --save-report \"Crawl Overview\"";

            // Configure process start info
            var processStartInfo = new ProcessStartInfo
            {
                FileName = screamingFrogExe,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            // Start Screaming Frog process
            using var process = Process.Start(processStartInfo);
            if (process == null)
            {
                Log("Failed to start Screaming Frog process.");
                return crawlResult;
            }

            // Log process output and errors
            process.OutputDataReceived += (s, e) => { if (e.Data != null) Log(e.Data); };
            process.ErrorDataReceived += (s, e) => { if (e.Data != null) Console.Error.WriteLine(e.Data); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            process.WaitForExit();

            Log("Screaming Frog completed.");

            // Determine issues and pages-with-js CSV paths based on given outputFolder
            string issuesFilePath = Path.Combine(outputFolder, config["Output:ScreamingFrog:IssuesDir"], config["Output:ScreamingFrog:IssuesOverviewCsv"]);
            string pagesWithJsPath = Path.Combine(outputFolder, config["Output:ScreamingFrog:PagesWithJavascriptIssuesCsv"]);

            // If not a monthly run we expect the Issues Overview CSV; otherwise pages-with-js is enough
            bool issuesExists = File.Exists(issuesFilePath);
            bool pagesWithJsExists = File.Exists(pagesWithJsPath);

            if (!issuesExists && selectedRunFrequency != "monthly")
            {
                Log($"No issues file found for {domain} at {issuesFilePath}");
                return crawlResult;
            }

            if (issuesExists)
            {
                var issueTypeCounts = File.ReadLines(issuesFilePath)
                    .Skip(1)
                    .Where(line => !string.IsNullOrWhiteSpace(line))
                    .Select(line => line.Split(new[] { '\t', ',' }, StringSplitOptions.None))
                    .Where(cols => cols.Length > 1 && !string.IsNullOrWhiteSpace(cols[1]))
                    .Select(cols => cols[1].Trim().Trim('"'))
                    .GroupBy(type => type, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.Count());

                crawlResult["issue"] = issueTypeCounts.TryGetValue("Issue", out var issueCount) ? issueCount : 0;
                crawlResult["warning"] = issueTypeCounts.TryGetValue("Warning", out var warningCount) ? warningCount : 0;
                crawlResult["opportunity"] = issueTypeCounts.TryGetValue("Opportunity", out var opportunityCount) ? opportunityCount : 0;

                var totalIssues = (int)crawlResult["issue"] + (int)crawlResult["warning"] + (int)crawlResult["opportunity"];
                crawlResult["total_issues"] = totalIssues;

                if (totalIssues > 0)
                    crawlResult["zip_file_url"] = zipFileUrl;
            }
            else if (pagesWithJsExists)
            {
                // For monthly runs set total_issues based on JS pages CSV count (exclude header)
                int jsCount = File.ReadLines(pagesWithJsPath).Skip(1).Count(line => !string.IsNullOrWhiteSpace(line));
                crawlResult["total_issues"] = jsCount;
                crawlResult["issue"] = 0;
                crawlResult["warning"] = 0;
                crawlResult["opportunity"] = 0;

                if (jsCount > 0)
                    crawlResult["zip_file_url"] = zipFileUrl;
            }
        }
        catch (Exception ex)
        {
            // Log any errors encountered
            Log($"screamingFrogPathTool Error: {ex.Message}");
        }

        // Return crawl summary result
        return crawlResult;
    });
}

/// <summary>
/// Generates a database-ready Jenkins build information CSV
/// </summary>
async Task GenerateDbJenkinsInfoCsv()
{
    // Check whether Jenkins CSV file already exists
    bool doesCsvFileExist = File.Exists(dbJenkinsCsv);

    // Write CSV header if file does not exist
    if (!doesCsvFileExist)
    {
        var outputCsvHeaders = new[]
        {
            "build_id",
            "job_name",
            "build_url",
            "run_datetime"
        };

        await File.WriteAllTextAsync(
            dbJenkinsCsv,
            string.Join(",", outputCsvHeaders)
        );
    }

    // Build Jenkins CSV row for current execution
    string jenkinsCsvRow =
        $"{buildId}," +
        $"{buildJobName}," +
        $"{buildUrl}," +
        $"{buildRunTime}";

    // Append Jenkins row to CSV with a newline
    await File.AppendAllTextAsync(
        dbJenkinsCsv,
        Environment.NewLine + jenkinsCsvRow
    );

    // Log successful Jenkins CSV write
    Log($"Jenkins info written to {dbJenkinsCsv}");
}

/// <summary>
/// Generates a database-ready site report CSV
/// </summary>
async Task GenerateDbSiteReportCsv()
{
    // Builder for output CSV content
    var outputCsvBuilder = new StringBuilder();

    // Output CSV header
    var outputCsvHeaders = new[]
    {
        "build_id",
        "job_name",
        "platform",
        "domain",
        "total_urls_evaluated",
        "total_issues",
        "issue",
        "warning",
        "opportunity",
        "zip_file_url",
        "run_datetime"
    };
    outputCsvBuilder.AppendLine(string.Join(",", outputCsvHeaders));

    // Append each site report record to CSV
    foreach (var siteReport in seoSpiderResults)
    {
        outputCsvBuilder.AppendLine(
            $"{siteReport["build_id"]}," +
            $"{siteReport["job_name"]}," +
            $"{siteReport["platform"]}," +
            $"{siteReport["domain"]}," +
            $"{siteReport["total_urls_evaluated"]}," +
            $"{siteReport["total_issues"]}," +
            $"{siteReport["issue"]}," +
            $"{siteReport["warning"]}," +
            $"{siteReport["opportunity"]}," +
            $"{siteReport["zip_file_url"]}," +
            $"{siteReport["run_datetime"]}"
        );
    }

    // Write final site report CSV to disk without trailing empty row
    // await File.WriteAllTextAsync(dbSiteReportsCsv, outputCsvBuilder.ToString().TrimEnd());

    // Log successful CSV generation
    // Log($"Site report CSV generated at: {dbSiteReportsCsv}");
}

/// <summary>
/// Generates a database-ready SEO result CSV
/// </summary>
async Task GenerateDbSeoResultCsv()
{
    // Validate input SEO score CSV file existence
    if (!File.Exists(staticSeoScoreCsv))
    {
        Log($"File not found: {staticSeoScoreCsv}");
        return;
    }

    // Read all lines from input SEO score CSV
    var inputCsvLines = await File.ReadAllLinesAsync(staticSeoScoreCsv);

    // Exit if CSV contains only header or no data
    if (inputCsvLines.Length <= 1)
        return;

    // Builder for output CSV content
    var outputCsvBuilder = new StringBuilder();

    // Output CSV header
    var outputCsvHeaders = new[]
    {
        "build_id",
        "url",
        "seo_score",
        "run_datetime",
        "period",
        "domain_info"
    };
    outputCsvBuilder.AppendLine(string.Join(",", outputCsvHeaders));

    // Process each SEO score row (skip header)
    for (int rowIndex = 1; rowIndex < inputCsvLines.Length; rowIndex++)
    {
        // Skip empty or whitespace-only rows
        if (string.IsNullOrWhiteSpace(inputCsvLines[rowIndex]))
            continue;

        // Split CSV row into columns
        var rowColumns = inputCsvLines[rowIndex].Split(',');

        // Extract page URL and SEO score
        string pageUrl = rowColumns.ElementAtOrDefault(1)?.Trim().Trim('"') ?? "";
        string seoScore = rowColumns.ElementAtOrDefault(2)?.Trim() ?? "";

        // Derive domain information from page URL
        string domainInfo = Uri.TryCreate(pageUrl, UriKind.Absolute, out Uri parsedUri)
            ? $"{parsedUri.Scheme}://{parsedUri.Host}/"
            : "";

        // Log invalid URL scenarios
        if (string.IsNullOrEmpty(domainInfo))
        {
            Log($"Invalid URL or domain not found: {pageUrl}");
        }

        // Append normalized SEO score row to output CSV
        outputCsvBuilder.AppendLine(
            $"{buildId}," +
            $"{pageUrl}," +
            $"{seoScore}," +
            $"{buildRunTime}," +
            $"{selectedRunFrequency}," +
            $"{domainInfo}"
        );
    }

    // Write final SEO result CSV to disk
    await File.WriteAllTextAsync(dbSeoScoreCsv, outputCsvBuilder.ToString().TrimEnd());

    // Log successful CSV generation
    Log($"Seo result CSV generated at: {dbSeoScoreCsv}");
}

/// <summary>
/// Generates a database-ready Issues Overview CSV from a Screaming Frog Issues Overview report
/// </summary>
async Task GenerateDbIssuesOverViewCsv(string inputCsvPath, string outputCsvPath)
{
    // Validate input CSV file existence
    if (!File.Exists(inputCsvPath))
    {
        Log($"File not found: {inputCsvPath}");
        return;
    }

    // Builder for output CSV content
    var outputCsvBuilder = new StringBuilder();

    // Output CSV header
    var outputCsvHeaders = new[]
    {
        "build_id",
        "site_key",
        "domain",
        "run_datetime",
        "period",
        "issue_name",
        "issue_type",
        "issue_priority",
        "urls",
        "percent_of_total",
        "description",
        "how_to_fix",
        "Dev_url",
        "domain_info"
    };
    outputCsvBuilder.AppendLine(string.Join(",", outputCsvHeaders));

    // Initialize CSV parser for input file
    using (var csvParser = new TextFieldParser(inputCsvPath))
    {
        // Configure CSV parsing rules
        csvParser.TextFieldType = FieldType.Delimited;
        csvParser.SetDelimiters(",");
        csvParser.HasFieldsEnclosedInQuotes = true;

        // Skip input CSV header row
        csvParser.ReadLine();

        // Resolve site configuration based on input file
        string siteDomainInfo = "";
        string siteDomain = "";
        string siteKey = "";

        if (inputCsvPath == staticSfIssuesOverviewCsv)
        {
            siteDomainInfo = config["Sites:StaticSite:BaseUrl"];
            siteDomain = config["Sites:StaticSite:BaseUrl"];
            siteKey = config["Sites:StaticSite:Key"];
        }
        else if (inputCsvPath == DevSfIssuesOverviewCsv)
        {
            siteDomainInfo = config["Sites:DevSite:BaseUrl"];
            siteDomain = config["Sites:DevSite:BaseUrl"];
            siteKey = config["Sites:DevSite:Key"];
        }

        // Process each issue row
        while (!csvParser.EndOfData)
        {
            // Read current CSV row
            var rowFields = csvParser.ReadFields();

            // Skip empty or invalid rows
            if (rowFields == null || rowFields.Length == 0)
                continue;

            // Extract issue details from CSV columns
            string issueName = rowFields.ElementAtOrDefault(0) ?? "";
            string issueType = rowFields.ElementAtOrDefault(1) ?? "";
            string issuePriority = rowFields.ElementAtOrDefault(2) ?? "";
            string affectedUrlsCount = rowFields.ElementAtOrDefault(3) ?? "";
            string percentOfTotalUrls = rowFields.ElementAtOrDefault(4) ?? "";
            string issueDescription = rowFields.ElementAtOrDefault(5) ?? "";
            string recommendedFix = rowFields.ElementAtOrDefault(6) ?? "";
            string DevDocumentationUrl = rowFields.ElementAtOrDefault(7) ?? "";

            // Append normalized issue row to output CSV
            outputCsvBuilder.AppendLine(
                $"\"{buildId}\"," +
                $"\"{siteKey}\"," +
                $"\"{siteDomain}\"," +
                $"\"{buildRunTime}\"," +
                $"\"{selectedRunFrequency}\"," +
                $"\"{issueName.Replace("\"", "\"\"")}\"," +
                $"\"{issueType.Replace("\"", "\"\"")}\"," +
                $"\"{issuePriority.Replace("\"", "\"\"")}\"," +
                $"\"{affectedUrlsCount.Replace("\"", "\"\"")}\"," +
                $"\"{percentOfTotalUrls}\"," +
                $"\"{issueDescription.Replace("\"", "\"\"")}\"," +
                $"\"{recommendedFix.Replace("\"", "\"\"")}\"," +
                $"\"{DevDocumentationUrl.Replace("\"", "\"\"")}\"," +
                $"\"{siteDomainInfo}\""
            );
        }
    }

    // Write final CSV output to disk
    await File.WriteAllTextAsync(outputCsvPath, outputCsvBuilder.ToString(), Encoding.UTF8);

    // Log successful CSV generation
    Log($"CSV saved: {outputCsvPath}");
}

async Task GenerateDbPagesWithJavascriptIssuesCsv(string inputCsvPath, string outputCsvPath)
{
    if (!File.Exists(inputCsvPath))
    {
        Log($"File not found: {inputCsvPath}");
        return;
    }

    var outputCsvBuilder = new StringBuilder();

    // Output CSV Header
    var outputHeaders = new[]
    {
        "address",
        "issue_level",
        "description",
        "stack_trace",
        "issue_url",
        "site_crawled",
        "domain_info",
        "run_datetime",
        "period"
    };

    outputCsvBuilder.AppendLine(string.Join(",", outputHeaders));

    // -----------------------------
    // Site Configuration (same pattern)
    // -----------------------------
    string siteCrawled = string.Empty;
    string siteDomainInfo = string.Empty;

    if (inputCsvPath == staticPagesWithJavascriptIssuesCsv)
    {
        siteCrawled = config["Sites:StaticSite:BaseUrl"];
        siteDomainInfo = config["Sites:StaticSite:BaseUrl"];
    }
    else if (inputCsvPath == DevSfPagesWithJavascriptIssuesCsv)
    {
        siteCrawled = config["Sites:DevSite:BaseUrl"];
        siteDomainInfo = config["Sites:DevSite:BaseUrl"];
    }

    // -----------------------------
    // CSV Parser Setup
    // -----------------------------
    using var csvParser = new TextFieldParser(inputCsvPath)
    {
        TextFieldType = FieldType.Delimited,
        HasFieldsEnclosedInQuotes = true
    };

    csvParser.SetDelimiters("\t", ",");

    bool isHeaderRow = true;

    // -----------------------------
    // CSV Processing Loop
    // -----------------------------
    while (!csvParser.EndOfData)
    {
        var rowFields = csvParser.ReadFields();

        if (rowFields == null || rowFields.Length == 0)
            continue;

        // Skip header
        if (isHeaderRow)
        {
            isHeaderRow = false;
            continue;
        }

        string address     = rowFields.ElementAtOrDefault(0) ?? string.Empty;
        string level       = rowFields.ElementAtOrDefault(1) ?? string.Empty;
        string description = rowFields.ElementAtOrDefault(2) ?? string.Empty;
        string stackTrace  = rowFields.ElementAtOrDefault(3) ?? string.Empty;
        string issueUrl    = rowFields.ElementAtOrDefault(4) ?? string.Empty;

        if (string.IsNullOrWhiteSpace(address))
            continue;

        outputCsvBuilder.AppendLine(
            $"\"{address}\"," +
            $"\"{level}\"," +
            $"\"{description}\"," +
            $"\"{stackTrace}\"," +
            $"\"{issueUrl}\"," +
            $"\"{siteCrawled}\"," +
            $"\"{siteDomainInfo}\"," +
            $"\"{buildRunTime}\"," +
            $"\"{selectedRunFrequency}\"");
    }

    await File.WriteAllTextAsync(outputCsvPath, outputCsvBuilder.ToString(), Encoding.UTF8);
    Log($"Pages with JavaScript issues DB CSV generated: {outputCsvPath}");
}

async Task CombinePagesWithJavascriptIssuesCsv(IEnumerable<string> inputCsvFiles, string outputCsvPath)
{
    var outputCsvBuilder = new StringBuilder();

    var outputHeaders = new[]
    {
        "address",
        "issue_level",
        "description",
        "stack_trace",
        "issue_url",
        "site_crawled",
        "domain_info",
        "run_datetime",
        "period"
    };

    outputCsvBuilder.AppendLine(string.Join(",", outputHeaders));

    // Determine site info from output path
    string siteCrawled = string.Empty;
    string siteDomainInfo = string.Empty;
    if (outputCsvPath == dbStaticPagesWithJavascriptIssuesCsv)
    {
        siteCrawled = config["Sites:StaticSite:BaseUrl"];
        siteDomainInfo = config["Sites:StaticSite:BaseUrl"];
    }
    else if (outputCsvPath == dbDevPagesWithJavascriptIssuesCsv)
    {
        siteCrawled = config["Sites:DevSite:BaseUrl"];
        siteDomainInfo = config["Sites:DevSite:BaseUrl"];
    }

    var seenAddresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    foreach (var inputFile in inputCsvFiles ?? Enumerable.Empty<string>())
    {
        if (!File.Exists(inputFile)) continue;

        using var csvParser = new TextFieldParser(inputFile)
        {
            TextFieldType = FieldType.Delimited,
            HasFieldsEnclosedInQuotes = true
        };
        csvParser.SetDelimiters("\t", ",");

        bool isHeader = true;
        while (!csvParser.EndOfData)
        {
            var fields = csvParser.ReadFields();
            if (fields == null || fields.Length == 0) continue;
            if (isHeader) { isHeader = false; continue; }

            string address = fields.ElementAtOrDefault(0) ?? string.Empty;
            if (string.IsNullOrWhiteSpace(address)) continue;
            if (seenAddresses.Contains(address)) continue;
            seenAddresses.Add(address);

            string level = fields.ElementAtOrDefault(1) ?? string.Empty;
            string description = fields.ElementAtOrDefault(2) ?? string.Empty;
            string stackTrace = fields.ElementAtOrDefault(3) ?? string.Empty;
            string issueUrl = fields.ElementAtOrDefault(4) ?? string.Empty;

            outputCsvBuilder.AppendLine(
                $"\"{address}\"," +
                $"\"{level}\"," +
                $"\"{description.Replace("\"", "\"\"")}\"," +
                $"\"{stackTrace.Replace("\"", "\"\"")}\"," +
                $"\"{issueUrl}\"," +
                $"\"{siteCrawled}\"," +
                $"\"{siteDomainInfo}\"," +
                $"\"{buildRunTime}\"," +
                $"\"{selectedRunFrequency}\"");
        }
    }

    // Ensure directory exists
    Directory.CreateDirectory(Path.GetDirectoryName(outputCsvPath) ?? dbDir);
    await File.WriteAllTextAsync(outputCsvPath, outputCsvBuilder.ToString(), Encoding.UTF8);
    Log($"Combined Pages with JavaScript issues DB CSV generated: {outputCsvPath}");
}

/// <summary>
/// Reads a Screaming Frog Crawl Overview CSV and converts it into
/// a normalized database-ready CSV format.
/// </summary>
async Task GenerateDbCrawlOverviewCsv(string inputCsvPath, string outputCsvPath)
{
    // Validate input file
    if (!File.Exists(inputCsvPath))
    {
        Log($"File not found: {inputCsvPath}");
        return;
    }

    var outputCsvBuilder = new StringBuilder();

    
    // Output CSV Header
    var outputHeaders = new[]
    {
        "build_id",
        "site_key",
        "site_crawled",
        "start_date",
        "start_time",
        "section",
        "metric_name",
        "urls",
        "percent_of_total",
        "total_urls",
        "description",
        "run_datetime",
        "period",
        "domain_info"
    };

    outputCsvBuilder.AppendLine(string.Join(",", outputHeaders));

    
    // Site Configuration
    string siteDomainInfo = string.Empty;
    string siteBaseUrl = string.Empty;
    string siteKey = string.Empty;

    if (inputCsvPath == staticSfCrawlOverviewCsv)
    {
        siteDomainInfo = config["Sites:StaticSite:BaseUrl"];
        siteBaseUrl = config["Sites:StaticSite:BaseUrl"];
        siteKey = config["Sites:StaticSite:Key"];
    }
    else if (inputCsvPath == DevSfCrawlOverviewCsv)
    {
        siteDomainInfo = config["Sites:DevSite:BaseUrl"];
        siteBaseUrl = config["Sites:DevSite:BaseUrl"];
        siteKey = config["Sites:DevSite:Key"];
    }

    // CSV Parser Setup
    using var csvParser = new TextFieldParser(inputCsvPath)
    {
        TextFieldType = FieldType.Delimited,
        HasFieldsEnclosedInQuotes = true
    };
    csvParser.SetDelimiters("\t", ",");

    
    // Metadata extracted from CSV
    string crawledSiteUrl = string.Empty;
    string crawlStartDate = string.Empty;
    string crawlStartTime = string.Empty;

    // Table parsing state
    string currentSectionName = string.Empty;
    bool isInsideMetricsTable = false;

    // CSV Processing Loop
    while (!csvParser.EndOfData)
    {
        var rowFields = csvParser.ReadFields();

        // Skip invalid or empty rows
        if (rowFields == null || rowFields.Length == 0 || string.IsNullOrWhiteSpace(rowFields[0]))
            continue;

        string firstColumnValue = rowFields[0];
        string secondColumnValue = rowFields.ElementAtOrDefault(1) ?? string.Empty;

        // Metadata Rows
        if (firstColumnValue == "Site Crawled")
        {
            crawledSiteUrl = secondColumnValue;
            continue;
        }

        if (firstColumnValue == "Start Date")
        {
            crawlStartDate = secondColumnValue;
            continue;
        }

        if (firstColumnValue == "Start Time")
        {
            crawlStartTime = secondColumnValue;
            continue;
        }

        // Table Start Marker
        if (firstColumnValue == "Summary")
        {
            isInsideMetricsTable = true;
            currentSectionName = firstColumnValue;
            continue;
        }

        // Section Headers (single-column rows)
        if (rowFields.Length == 1)
        {
            currentSectionName = firstColumnValue;
            continue;
        }

        // Special Section Header
        if (firstColumnValue == "Response Time (Seconds)")
        {
            currentSectionName = firstColumnValue;
            continue;
        }

        // Skip everything until metrics table begins
        if (!isInsideMetricsTable)
            continue;

        // Metric Row Extraction
        string metricName = rowFields[0];
        string affectedUrls = rowFields.ElementAtOrDefault(1) ?? string.Empty;
        string percentOfTotal = rowFields.ElementAtOrDefault(2)?.Replace("%", "") ?? string.Empty;
        string totalUrls = rowFields.ElementAtOrDefault(3) ?? string.Empty;
        string metricDescription = rowFields.ElementAtOrDefault(4) ?? string.Empty;
        
        // Append Normalized CSV Row
        outputCsvBuilder.AppendLine(
            $"\"{buildId}\"," +
            $"\"{siteKey}\"," +
            $"\"{crawledSiteUrl}\"," +
            $"\"{crawlStartDate}\"," +
            $"\"{crawlStartTime}\"," +
            $"\"{currentSectionName}\"," +
            $"\"{metricName}\"," +
            $"\"{affectedUrls}\"," +
            $"\"{percentOfTotal}\"," +
            $"\"{totalUrls}\"," +
            $"\"{metricDescription}\"," +
            $"\"{buildRunTime}\"," +
            $"\"{selectedRunFrequency}\"," +
            $"\"{siteDomainInfo}\""
        );
    }

    // Write Output CSV
    await File.WriteAllTextAsync(outputCsvPath, outputCsvBuilder.ToString(), Encoding.UTF8);
    Log($"Crawl overview DB CSV generated: {outputCsvPath}");
}

/// <summary>
/// Generates a merged CSV of issues with addresses and indexability from input CSV files.
/// Validates inputs, maps Screaming Frog overview data, and produces a normalized output CSV.
/// </summary>
async Task GenerateDbFinalIssuesAddressCsv(string inputCsvDir, string outputCsvPath)
{
    // Validate input directory
    if (!Directory.Exists(inputCsvDir))
    {
        Log($"Directory not found: {inputCsvDir}");
        return;
    }

    var csvOutputBuilder = new StringBuilder();

    // Output CSV headers
    var outputHeaders = new[]
    {
        "issue_name",
        "issue_type",
        "issue_priority",
        "overview_urls",
        "overview_percent_of_total",
        "address",
        "indexability",
        "build_id",
        "run_datetime",
        "period",
        "domain_info",
        "indexability_status"
    };
    csvOutputBuilder.AppendLine(string.Join(",", outputHeaders));

    // Determine site-specific configuration
    string siteDomainInfo = "";
    string sfIssuesOverviewCsv = "";

    if (inputCsvDir == staticSfIssuesDir)
    {
        siteDomainInfo = config["Sites:StaticSite:BaseUrl"];
        sfIssuesOverviewCsv = staticSfIssuesOverviewCsv;
    }
    else if (inputCsvDir == DevSfIssuesDir)
    {
        siteDomainInfo = config["Sites:DevSite:BaseUrl"];
        sfIssuesOverviewCsv = DevSfIssuesOverviewCsv;
    }

    // Validate Screaming Frog CSV overview file
    if (!File.Exists(sfIssuesOverviewCsv))
    {
        Log($"Screaming Frog CSV Overview File not found: {sfIssuesOverviewCsv}");
        return;
    }

    // Convert Screaming Frog CSV overview to JSON
    string sfIssuesOverviewJson = await ConvertIssuesOverviewCsvToJson(sfIssuesOverviewCsv);

    // Get all CSV files in the directory
    var csvFiles = Directory.GetFiles(inputCsvDir, "*.csv", System.IO.SearchOption.TopDirectoryOnly);

    foreach (var csvFile in csvFiles)
    {
        using var csvParser = new TextFieldParser(csvFile);
        csvParser.TextFieldType = FieldType.Delimited;
        csvParser.SetDelimiters(",", "\t"); // Support both comma and tab
        csvParser.HasFieldsEnclosedInQuotes = true;

        // Column indices
        int addressColumnIndex = -1;
        int indexabilityColumnIndex = -1;
        int indexabilityStatusColumnIndex = -1; 

        // Read headers and determine column indices
       if (!csvParser.EndOfData)
        {
            var headers = csvParser.ReadFields();

            for (int i = 0; i < headers.Length; i++)
            {
                string header = headers[i].Trim();

                if (string.Equals(header, "address", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(header, "source", StringComparison.OrdinalIgnoreCase))
                    addressColumnIndex = i;

                if (string.Equals(header, "indexability", StringComparison.OrdinalIgnoreCase))
                    indexabilityColumnIndex = i;

                if (string.Equals(header, "indexability status", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(header, "indexability_status", StringComparison.OrdinalIgnoreCase))
                    indexabilityStatusColumnIndex = i; // ✅ NEW
            }
        }

        // Read each row from the CSV
        while (!csvParser.EndOfData)
        {
            var row = csvParser.ReadFields();
            if (row == null || row.Length == 0) continue;

            // Extract values safely
            string address = (addressColumnIndex >= 0 && addressColumnIndex < row.Length)
                ? row[addressColumnIndex].Trim()
                : "";

            string indexability = (indexabilityColumnIndex >= 0 && indexabilityColumnIndex < row.Length)
                ? row[indexabilityColumnIndex].Trim()
                : "";

            string indexabilityStatus = (indexabilityStatusColumnIndex >= 0 &&
                             indexabilityStatusColumnIndex < row.Length)
                            ? row[indexabilityStatusColumnIndex].Trim(): "";
            // Skip address is empty 
            if (string.IsNullOrWhiteSpace(address)) continue;

            // Deserialize Screaming Frog issues overview JSON
            var issuesOverviewList = JsonSerializer.Deserialize<List<Dictionary<string, string>>>(sfIssuesOverviewJson);

            string csvFileName = Path.GetFileName(csvFile);

            // Find matching issue based on CSV file name
            var matchedIssue = issuesOverviewList?.FirstOrDefault(issue =>
                issue.TryGetValue("issue_csv_url", out var url) &&
                !string.IsNullOrWhiteSpace(url) &&
                csvFileName.Contains(Path.GetFileName(url), StringComparison.OrdinalIgnoreCase));

            // Skip if matched issue is null  
            if (matchedIssue == null) continue;

            // Extract issue details
            string issueName = matchedIssue?["issue_name"];
            string issueType = matchedIssue?["issue_type"] ?? "";
            string issuePriority = matchedIssue?["issue_priority"] ?? "";
            string overviewUrls = matchedIssue?["urls"] ?? "";
            string overviewPercent = matchedIssue?["percent_of_total"] ?? "";

            // Append row to output CSV
            csvOutputBuilder.AppendLine(
                $"\"{issueName}\"," +
                $"\"{issueType}\"," +
                $"\"{issuePriority}\"," +
                $"\"{overviewUrls}\"," +
                $"\"{overviewPercent}\"," +
                $"\"{address}\"," +
                $"\"{indexability}\"," +
                
                $"\"{buildId}\"," +
                $"\"{buildRunTime}\"," +
                $"\"{selectedRunFrequency}\"," +
                $"\"{siteDomainInfo}\","+
                $"\"{indexabilityStatus}\""
            );
        }
    }

    // Write final merged CSV
    await File.WriteAllTextAsync(outputCsvPath, csvOutputBuilder.ToString(), Encoding.UTF8);
    Log($"Final Issues Address CSV generated: {outputCsvPath} (from {csvFiles.Length} input files)");
}

/// <summary>
/// Converts a string to a safe CSV file name by removing invalid characters and normalizing.
/// </summary>
static string ToSafeCsvFileName(string input)
{
    if (string.IsNullOrWhiteSpace(input))
        return string.Empty;

    // Remove invalid characters : < > -
    string cleanedInput = Regex.Replace(input, @"[:<>-]", "");

    // Convert to lowercase for consistency
    cleanedInput = cleanedInput.ToLowerInvariant();

    // Replace spaces with underscores
    cleanedInput = Regex.Replace(cleanedInput, @"\s+", "_");
    cleanedInput = Regex.Replace(cleanedInput, @"\.txt$", "_txt", RegexOptions.IgnoreCase);

    // Trim leading/trailing underscores and add .csv extension
    return cleanedInput.Trim('_') + ".csv";
}

/// <summary>
/// Converts a Screaming Frog issues overview CSV to JSON, keeping only selected fields.
/// </summary>
async Task<string> ConvertIssuesOverviewCsvToJson(string csvFilePath)
{
    return await Task.Run(() =>
    {
        var issueRecords = new List<Dictionary<string, string>>();

        // Map CSV headers to JSON keys (only keep wanted fields)
        var csvToJsonFieldMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Issue Name", "issue_name" },
            { "Issue Type", "issue_type" },
            { "Issue Priority", "issue_priority" },
            { "URLs", "urls" },
            { "% of Total", "percent_of_total" }
        };

        using var csvParser = new TextFieldParser(csvFilePath);
        csvParser.TextFieldType = FieldType.Delimited;
        csvParser.SetDelimiters(",", "\t");
        csvParser.HasFieldsEnclosedInQuotes = true;

        if (csvParser.EndOfData)
            return "[]";

        // Read CSV headers
        string[] headers = csvParser.ReadFields();

        while (!csvParser.EndOfData)
        {
            var fields = csvParser.ReadFields();
            if (fields == null || fields.Length == 0) 
                continue; // Skip empty rows

            var issueRecord = new Dictionary<string, string>();
            string issueNameValue = string.Empty;

            // Map CSV fields to JSON keys
            for (int colIndex = 0; colIndex < headers.Length; colIndex++)
            {
                string csvHeader = headers[colIndex];

                if (!csvToJsonFieldMap.ContainsKey(csvHeader))
                    continue; // Skip unwanted columns

                string jsonKey = csvToJsonFieldMap[csvHeader];
                string value = colIndex < fields.Length ? fields[colIndex] : "";

                issueRecord[jsonKey] = value;

                if (jsonKey == "issue_name")
                    issueNameValue = value;
            }

            // Add safe CSV file name based on issue name
            if (!string.IsNullOrWhiteSpace(issueNameValue))
            {
                issueRecord["issue_csv_url"] = ToSafeCsvFileName(issueNameValue);
            }

            issueRecords.Add(issueRecord);
        }

        return JsonSerializer.Serialize(issueRecords, new JsonSerializerOptions
        {
            WriteIndented = true
        });
    });
}

/// <summary>
/// Send a SEO Report Email
/// </summary>
async Task SendSeoReportEmail()
{
    try
    {
        // Validate configuration
        string smtpFrom = config["Smtp:From"] ?? "";
        string smtpHost = config["Smtp:Host"] ?? "";
        string smtpUser = config["Smtp:User"] ?? "";
        string smtpPass = config["Smtp:Password"] ?? "";
        string dailySubject = $"{config["Smtp:DailySubject"] ?? "SEO Daily Report"} - {buildRunTime}";
        string weeklySubject = $"{config["Smtp:WeeklySubject"] ?? "SEO Weekly Report"} - {buildRunTime}";
        int smtpPort = int.TryParse(config["Smtp:Port"], out var port) ? port : 587;

        // Ensure SEO results exist
        if (seoSpiderResults == null)
        {
            Log("No SEO results found. Initializing empty list.");
            seoSpiderResults = new List<Dictionary<string, object>>();
        }

        var htmlBodyBuilder = new StringBuilder();

        // Monthly subject
        string monthlySubject = $"{config["Smtp:MonthlySubject"] ?? "SEO Monthly Report"} - {buildRunTime}";

        // Start HTML
        htmlBodyBuilder.AppendLine("<html>");
        htmlBodyBuilder.AppendLine("<body style='font-family:Aptos,Segoe UI,Arial,sans-serif;font-size:16px;color:#333;'>");

        // Greeting and period-specific messaging
        string periodLabel = selectedRunFrequency == "monthly" ? "monthly" : (selectedRunFrequency == "daily" ? "daily" : "weekly");
        htmlBodyBuilder.AppendLine("<p>Hi Team,</p>");
        htmlBodyBuilder.AppendLine($"<p>The {periodLabel} SEO crawl report is below. This version is optimized for printing.</p>");

        // Prepare table data. For monthly runs, combine rows by domain to avoid duplicates.
        IEnumerable<Dictionary<string, object>> tableItems;
        if (selectedRunFrequency == "monthly")
        {
            tableItems = seoSpiderResults
                .GroupBy(s => (s.GetValueOrDefault("domain") ?? "").ToString(), StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    var platforms = g.Select(x => x.GetValueOrDefault("platform")?.ToString())
                                     .Where(p => !string.IsNullOrWhiteSpace(p))
                                     .Distinct(StringComparer.OrdinalIgnoreCase);

                    return new Dictionary<string, object>
                    {
                        ["platform"] = string.Join(", ", platforms),
                        ["domain"] = g.Key,
                        ["total_urls_evaluated"] = g.Sum(x => Convert.ToInt32(x.GetValueOrDefault("total_urls_evaluated") ?? 0)),
                        ["total_issues"] = g.Sum(x => Convert.ToInt32(x.GetValueOrDefault("total_issues") ?? 0)),
                        ["issue"] = g.Sum(x => Convert.ToInt32(x.GetValueOrDefault("issue") ?? 0)),
                        ["warning"] = g.Sum(x => Convert.ToInt32(x.GetValueOrDefault("warning") ?? 0)),
                        ["opportunity"] = g.Sum(x => Convert.ToInt32(x.GetValueOrDefault("opportunity") ?? 0))
                    };
                })
                .ToList();
        }
        else
        {
            tableItems = seoSpiderResults;
        }

        // Table container
        htmlBodyBuilder.AppendLine("<div style='overflow-x:auto;'>");

        // Start table
        htmlBodyBuilder.AppendLine("<table border='1' cellpadding='6' cellspacing='0' style='border-collapse:collapse; width:100%;'>");

        // Header row
        htmlBodyBuilder.AppendLine("<tr style='background-color:#f2f2f2; font-weight:bold; text-align:center;'>");
        string[] headers = { "Platform", "Domain", "Total URLs", "Total Issues", "Issue", "Warning", "Opportunity" };
        foreach (var header in headers)
        {
            htmlBodyBuilder.AppendLine($"<th style='text-align:center;'>{header}</th>");
        }

        // Data rows
        foreach (var seoItem in tableItems)
        {
            htmlBodyBuilder.AppendLine("<tr style='text-align:center;'>");
            htmlBodyBuilder.AppendLine($"<td>{seoItem.GetValueOrDefault("platform") ?? ""}</td>");
            htmlBodyBuilder.AppendLine($"<td>{seoItem.GetValueOrDefault("domain") ?? ""}</td>");
            htmlBodyBuilder.AppendLine($"<td>{seoItem.GetValueOrDefault("total_urls_evaluated") ?? 0}</td>");
            htmlBodyBuilder.AppendLine($"<td>{seoItem.GetValueOrDefault("total_issues") ?? 0}</td>");
            htmlBodyBuilder.AppendLine($"<td>{seoItem.GetValueOrDefault("issue") ?? 0}</td>");
            htmlBodyBuilder.AppendLine($"<td>{seoItem.GetValueOrDefault("warning") ?? 0}</td>");
            htmlBodyBuilder.AppendLine($"<td>{seoItem.GetValueOrDefault("opportunity") ?? 0}</td>");
            htmlBodyBuilder.AppendLine("</tr>");
        }

        // Close table
        htmlBodyBuilder.AppendLine("</table>");
        htmlBodyBuilder.AppendLine("</div>");

        // Footer
        htmlBodyBuilder.AppendLine("<p><b>Note:</b> You may also review the attached file for detailed URLs and issue types.</p>");
        if (selectedRunFrequency == "daily")
            htmlBodyBuilder.AppendLine("<p>Automation will run daily at 5 PM IST on every business day.</p>");
        else if (selectedRunFrequency == "monthly")
            htmlBodyBuilder.AppendLine("<p>This automation runs once a month.</p>");
        else
            htmlBodyBuilder.AppendLine("<p>This automation runs once a week.</p>");

        htmlBodyBuilder.AppendLine("<p>Regards,<br>SEO Automation Team</p>");

        // Close body and html
        htmlBodyBuilder.AppendLine("</body>");
        htmlBodyBuilder.AppendLine("</html>");

        // Prepare MailMessage
        using var mailMessage = new MailMessage
        {
            From = new MailAddress(smtpFrom),
            Subject = selectedRunFrequency == "daily" ? dailySubject : (selectedRunFrequency == "monthly" ? monthlySubject : weeklySubject),
            Body = htmlBodyBuilder.ToString(),
            IsBodyHtml = true
        };

        var smtpToList = config.GetSection("Smtp:To").Get<string[]>();
        if (smtpToList == null || smtpToList.Length == 0)
        {
            Log("SMTP To not configured");
            return;
        }

        // Add recipients to MailMessage
        foreach (var recipient in smtpToList)
        {
            mailMessage.To.Add(recipient.Trim());
        }

        // Attach file if exists
        if (!string.IsNullOrWhiteSpace(outputSeoZip) && File.Exists(outputSeoZip))
        {
            
            long fileSizeBytes = new FileInfo(outputSeoZip).Length;
            double fileSizeMB = fileSizeBytes / (1024.0 * 1024.0);
            Log($"ZIP file size: {fileSizeMB:F2} MB");

            mailMessage.Attachments.Add(new Attachment(outputSeoZip));
            Log($"Attached zip: {outputSeoZip}");
        }
        else
        {
            Log($"Zip file not found or path invalid: {outputSeoZip}");
        }

        // Configure SMTP client
        using var smtpClient = new SmtpClient(smtpHost, smtpPort)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(smtpUser, smtpPass)
        };

        // Send email asynchronously
        await smtpClient.SendMailAsync(mailMessage);
        Log("Email sent successfully!");
    }
    catch (Exception ex)
    {
        Log($"MailSend Error: {ex.Message}");
    }
}
