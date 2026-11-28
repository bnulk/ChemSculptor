using ChemSculptor.Reporting;
using ChemSculptor.Reporting.Packaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ChemSculptor.Api;

/// <summary>成果包 API 端点。</summary>
public static class PackageEndpoints
{
    /// <summary>登记成果包创建、状态、清单和下载路由。</summary>
    public static IEndpointRouteBuilder MapPackageEndpoints(
        IEndpointRouteBuilder app)
    {
        EndpointRouteBuilderExtensions.MapPost(
            app,
            "/packages",
            CreateAsync);

        RouteGroupBuilder packages =
            EndpointRouteBuilderExtensions.MapGroup(app, "/packages");
        EndpointRouteBuilderExtensions.MapGet(
            packages,
            "/{id}",
            GetStatusAsync);
        EndpointRouteBuilderExtensions.MapGet(
            packages,
            "/{id}/status",
            GetStatusAsync);
        EndpointRouteBuilderExtensions.MapGet(
            packages,
            "/{id}/manifest",
            GetManifestAsync);
        EndpointRouteBuilderExtensions.MapGet(
            packages,
            "/{id}/files/{**path}",
            DownloadFileAsync);
        EndpointRouteBuilderExtensions.MapGet(
            packages,
            "/{id}/zip",
            DownloadZipAsync);
        return app;
    }

    private static async Task<IResult> CreateAsync(
        PackageCreateRequest request,
        ReportPackageApiService service,
        CancellationToken cancellationToken)
    {
        PackageCreateResponse response = await service.CreateAsync(
            request,
            cancellationToken);

        if (!response.Succeeded)
        {
            return Results.Conflict(response);
        }

        string location = "/packages/"
            + Uri.EscapeDataString(response.PackageId)
            + "/status";
        return Results.Created(location, response);
    }

    private static IResult GetStatusAsync(
        string id,
        ReportPackageApiService service)
    {
        PackageStatusResponse? response = service.GetStatus(id);
        if (response == null)
        {
            ApiError error = new ApiError();
            error.Error = "没有找到成果包或根工作流：" + id;
            return Results.NotFound(error);
        }

        return Results.Ok(response);
    }

    private static async Task<IResult> GetManifestAsync(
        string id,
        ReportPackageApiService service,
        CancellationToken cancellationToken)
    {
        ReportPackageRecord? record = service.FindRecord(id);
        if (record == null)
        {
            ApiError error = new ApiError();
            error.Error = "没有找到成果包或根工作流：" + id;
            return Results.NotFound(error);
        }

        ReportPackageManifest? manifest =
            await service.ReadManifestAsync(record, cancellationToken);
        if (manifest == null)
        {
            ApiError error = new ApiError();
            error.Error = "成果包清单不存在。";
            return Results.NotFound(error);
        }

        return Results.Ok(manifest);
    }

    private static async Task<IResult> DownloadFileAsync(
        string id,
        string path,
        ReportPackageApiService service,
        CancellationToken cancellationToken)
    {
        ReportPackageRecord? record = service.FindRecord(id);
        if (record == null)
        {
            ApiError error = new ApiError();
            error.Error = "没有找到成果包或根工作流：" + id;
            return Results.NotFound(error);
        }

        string relativePath = Uri.UnescapeDataString(path ?? string.Empty);
        ReportPackageFileContent? content =
            await service.OpenFileAsync(
                record,
                relativePath,
                cancellationToken);
        if (content == null)
        {
            ApiError error = new ApiError();
            error.Error = "包内文件不存在或不允许下载：" + relativePath;
            return Results.NotFound(error);
        }

        return Results.File(
            content.Content,
            contentType: content.MediaType,
            fileDownloadName: content.DownloadFileName,
            enableRangeProcessing: true);
    }

    private static IResult DownloadZipAsync(
        string id,
        ReportPackageApiService service)
    {
        ReportPackageRecord? record = service.FindRecord(id);
        if (record == null)
        {
            ApiError error = new ApiError();
            error.Error = "没有找到成果包或根工作流：" + id;
            return Results.NotFound(error);
        }

        ReportPackageFileContent? content = service.OpenZip(record);
        if (content == null)
        {
            ApiError error = new ApiError();
            error.Error = "成果包 ZIP 不存在。";
            return Results.NotFound(error);
        }

        return Results.File(
            content.Content,
            contentType: content.MediaType,
            fileDownloadName: content.DownloadFileName,
            enableRangeProcessing: true);
    }
}