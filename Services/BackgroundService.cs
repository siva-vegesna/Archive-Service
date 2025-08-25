using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Archive_Service.Services
{
    public class BackgroundService : Microsoft.Extensions.Hosting.BackgroundService
    {
        private readonly IArchiveService _archiveService;
        private readonly ILogger<BackgroundService> _logger;
        private readonly IConfiguration _configuration;

        public BackgroundService(
            IArchiveService archiveService,
            ILogger<BackgroundService> logger,
            IConfiguration configuration)
        {
            _archiveService = archiveService;
            _logger = logger;
            _configuration = configuration;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                _logger.LogInformation("Service started.");

                await _archiveService.Archiveanddeleteservice(stoppingToken);

                _logger.LogInformation("Service completed.");

                Environment.Exit(0);

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while running the service.");
                Environment.Exit(1);

            }


        }

    }
}

