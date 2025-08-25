using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using System.Globalization;
using System.Net;


namespace Archive_Service.Services
{
    public class ArchiveService : IArchiveService
    {
        private readonly IMongoDatabase _appDb;
        private readonly ILogger<ArchiveService> _logger;

        public ArchiveService(IConfiguration configuration, ILogger<ArchiveService> logger)
        {
            if (configuration == null)
                throw new ArgumentNullException(nameof(configuration));

            _logger = logger ?? throw new ArgumentNullException(nameof(logger));

            var appConnection = configuration.GetConnectionString("ApplicationDatabase");
            var appDbName = configuration["MongoSettings:ApplicationDatabaseName"];

            if (string.IsNullOrEmpty(appConnection))
            {
                _logger.LogError("ApplicationDatabase connection string is missing or empty.");
            }

            if (string.IsNullOrEmpty(appDbName))
            {
                _logger.LogError("ApplicationDatabaseName is missing or empty.");
            }

            if (!string.IsNullOrEmpty(appConnection) && !string.IsNullOrEmpty(appDbName))
            {
                var appClient = new MongoClient(appConnection);
                _appDb = appClient.GetDatabase(appDbName);
                _logger.LogInformation("MongoDB connected successfully.");
            }
            else
            {
                _logger.LogCritical("MongoDB connection failed due to missing settings.");
            }
        }

        public async Task Archiveanddeleteservice(CancellationToken cancellationToken)
        {
            var configCollections = _appDb.GetCollection<Archive_ATRS>("Archive_ATRS");
            var configRecords = await configCollections.Find(FilterDefinition<Archive_ATRS>.Empty).ToListAsync(cancellationToken);

            var summaryMessages = new List<string>();
            var hasError = false;

            foreach (var config in configRecords)
            {
                try
                {
                    var sourceCollection = _appDb.GetCollection<BsonDocument>(config.CollectionName);
                    var caldate = DateTime.Now.AddDays(-config.NoOfDays);

                    var Totaldata = await sourceCollection
                        .Find(Builders<BsonDocument>.Filter.Exists(config.ColumnCondition, true))
                        .ToListAsync(cancellationToken);

                    var filterdata = Totaldata.Where(doc =>
                    {
                        if (!doc.Contains(config.ColumnCondition)) return false;

                        var value = doc[config.ColumnCondition];

                        if (value.IsBsonDateTime)
                            return value.ToUniversalTime() < caldate;

                        if (value.IsString && DateTime.TryParse(value.AsString, out var parsed))
                            return parsed < caldate;

                        return false;
                    }).ToList();

                    if (!filterdata.Any())
                    {
                        Console.WriteLine($"No data found in {config.CollectionName}.");
                        summaryMessages.Add($"No data found in {config.CollectionName}.");
                        continue;
                    }

                    if (config.ArchivalType.Equals("Archive", StringComparison.OrdinalIgnoreCase))
                    {
                        var archiveClient = new MongoClient($"mongodb://{config.TargetIP}");
                        var archiveDb = archiveClient.GetDatabase(config.TargetDB);
                        var archiveCollection = archiveDb.GetCollection<BsonDocument>(config.TargetCollectionName);

                        foreach (var data in filterdata)
                        {
                            var filterId = Builders<BsonDocument>.Filter.Eq("_id", data["_id"]);
                            await archiveCollection.ReplaceOneAsync(
                                filterId,
                                data,
                                new ReplaceOptions { IsUpsert = true },
                                cancellationToken);
                        }

                        var idsToRemove = filterdata.Select(d => d["_id"]).ToList();
                        var deleteFilter = Builders<BsonDocument>.Filter.In("_id", idsToRemove);
                        await sourceCollection.DeleteManyAsync(deleteFilter, cancellationToken);

                        Console.WriteLine($"Archived {filterdata.Count} from {config.CollectionName}.");
                        summaryMessages.Add($"Archived {filterdata.Count} records from {config.CollectionName}.");
                    }
                    else if (config.ArchivalType.Equals("Delete", StringComparison.OrdinalIgnoreCase))
                    {
                        var idsToRemove = filterdata.Select(d => d["_id"]).ToList();
                        var deleteFilter = Builders<BsonDocument>.Filter.In("_id", idsToRemove);
                        await sourceCollection.DeleteManyAsync(deleteFilter, cancellationToken);

                        summaryMessages.Add($"Deleted {filterdata.Count} records from {config.CollectionName}.");
                    }
                    else
                    {
                        _logger.LogInformation($"Unknown archive type for {config.CollectionName}");
                        summaryMessages.Add($"Unknown archive type for {config.CollectionName}.");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, $"Error processing {config.CollectionName}: {ex.Message}");
                    summaryMessages.Add($"Error processing {config.CollectionName}: {ex.Message}");
                    hasError = true;
                }
            }

            if (summaryMessages.Any())
            {
                var finalMessage = string.Join(" | ", summaryMessages);

                await InsertApplicationLog(
                    userId: "system",
                    employeeId: "system",
                    name: "ArchiveService",
                    eventType: hasError ? "Error" : "ArchiveService",
                    eventName: "ArchiveService",
                    method: "Post",
                    message: finalMessage,
                    responseStatus: hasError ? "Failed" : "Completed",
                    responseCode: hasError ? 500 : 200,
                    cancellationToken: cancellationToken
                );
            }
        }

        private async Task InsertApplicationLog(string userId, string employeeId, string name, string eventType, string eventName, string method,
                                           string message,
                                              string responseStatus,
                                              int responseCode,
                                              string? error = null,
                                              string? oldValue = "-",
                                              string? newValue = "-",
                                              string? comment = "-",
                                              CancellationToken cancellationToken = default)
        {
            try
            {
                var log = new ApplicationLog
                {
                    userId = userId,
                    employee_id = employeeId,
                    name = name,
                    role = "",
                    event_type = eventType,
                    eventName = eventName,
                    method = method,
                    host_url = Dns.GetHostName(),
                    message = message,
                    response_status = responseStatus,
                    response_code = responseCode,
                    error = error ?? "",
                    referer_url = "-",
                    client_ip = Dns.GetHostEntry(Dns.GetHostName())
                                   .AddressList.FirstOrDefault(ip => ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?
                                   .ToString() ?? "Unknown",
                    client_device = Environment.MachineName,
                    client_os_family = Environment.OSVersion.ToString(),
                    client_browser = "N/A",
                    client_language = CultureInfo.CurrentCulture.Name,
                    time = DateTime.Now,
                    displayDate = DateTime.Now.ToString("dd-MM-yyyy HH:mm:ss"),
                    oldValue = oldValue,
                    newValue = newValue,
                    comment = comment
                };
                var logCollection = _appDb.GetCollection<ApplicationLog>("applicationLogs");
                await logCollection.InsertOneAsync(log, cancellationToken: cancellationToken);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Application logging failed: {ex.Message}");
            }
        }


        public class Archive_ATRS
        {
            [BsonId]
            [BsonRepresentation(BsonType.ObjectId)]
            public string Id { get; set; }

            public string CollectionName { get; set; }
            public string ArchivalType { get; set; }
            public string ColumnCondition { get; set; }
            public int NoOfDays { get; set; }
            public string TargetIP { get; set; }
            public string TargetDB { get; set; }
            public string TargetCollectionName { get; set; }
        }
    }
    public class ApplicationLog
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; }
        public string? userId { get; set; }
        public string? employee_id { get; set; }
        public string? name { get; set; }
        public string? role { get; set; }
        public string? event_type { get; set; }

        [BsonElement("event")]
        public string? eventName { get; set; }
        public string? method { get; set; }
        public string? host_url { get; set; }
        public string? message { get; set; }
        public string? response_status { get; set; }
        public int? response_code { get; set; }
        public string? error { get; set; }
        public string? referer_url { get; set; }
        public string? client_ip { get; set; }
        public string? client_device { get; set; }
        public string? client_os_family { get; set; }
        public string? client_browser { get; set; }
        public string? client_language { get; set; }
        public DateTime? time { get; set; }
        public string? displayDate { get; set; }
        public string? oldValue { get; set; }
        public string? newValue { get; set; }
        public string? comment { get; set; }
    }
}