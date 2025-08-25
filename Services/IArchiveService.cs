using Archive_Service.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using MongoDB.Driver;
using MongoDB.Driver.Core.Configuration;
using System;
namespace Archive_Service.Services
{
    public interface IArchiveService
    {
        Task Archiveanddeleteservice(CancellationToken cancellationToken);

    }
}
