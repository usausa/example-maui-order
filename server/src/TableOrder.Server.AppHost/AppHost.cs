var builder = DistributedApplication.CreateBuilder(args);

builder.AddDotnetProject("server", "../TableOrder.Server.Web/TableOrder.Server.Web.csproj")
    .WithHttpHealthCheck("/health");

builder.Build().Run();
