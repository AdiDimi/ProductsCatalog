using AdsApi;
using AdsApi.Endpoints;
using AdsApi.Repositories;
using AdsApi.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace adsApiTests;

public class ProductsEndpointsTests : IClassFixture<WebApplicationFactory<Program>>
    {
    private readonly WebApplicationFactory<Program> _factory;

    public ProductsEndpointsTests(WebApplicationFactory<Program> factory)
        {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Test");
            builder.ConfigureServices(services =>
            {
                // Replace repository with in-memory implementation for tests
                services.AddSingleton<IAdRepository, InMemoryAdRepository>();
                services.AddSingleton<ProductService>();
                // Configure AdsRepositorySettings to use InMemory mode
                services.Configure<AdsRepositorySettings>(opts => opts.Mode = RepositoryMode.InMemory);
            });
        });
        }

    [Fact]
    public async Task Search_ReturnsProducts_And_PaginationHeaders()
        {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/api/products");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(res.Headers.Contains("X-Total-Count"));
        Assert.True(res.Headers.Contains("X-Page"));
        Assert.True(res.Headers.Contains("X-Page-Size"));

        var apiResp = await res.Content.ReadFromJsonAsync<ProductsEndpoints.ApiResponse<IEnumerable<Product>>>(GetJsonOptions());
        Assert.NotNull(apiResp);
        }

    [Fact]
    public async Task Get_ById_Returns_Product_And_Etag()
        {
        var client = _factory.CreateClient();
        // create a product first using positional record constructor
        var dto = new CreateProductDto("Test", "d", "c", 1.23m, 10, null);
        var createRes = await client.PostAsJsonAsync("/api/products", dto);
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var created = await createRes.Content.ReadFromJsonAsync<Product>(GetJsonOptions());
        Assert.NotNull(created);
        Assert.True(createRes.Headers.Location != null);
        Assert.True(createRes.Headers.ETag != null);

        var getRes = await client.GetAsync($"/api/products/{created!.Id}");
        Assert.Equal(HttpStatusCode.OK, getRes.StatusCode);
        Assert.True(getRes.Headers.ETag != null);
        var got = await getRes.Content.ReadFromJsonAsync<Product>(GetJsonOptions());
        Assert.Equal(created.Id, got!.Id);
        }

    [Fact]
    public async Task Put_Update_Product_With_IfMatch_Succeeds()
        {
        var client = _factory.CreateClient();
        var dto = new CreateProductDto("ToUpdate", "d", "c", 2m, 5, null);
        var createRes = await client.PostAsJsonAsync("/api/products", dto);
        var created = await createRes.Content.ReadFromJsonAsync<Product>(GetJsonOptions());
        var etag = createRes.Headers.ETag?.Tag;

        var update = new UpdateProductDto("Updated", null, null, null, null, null);
        var req = new HttpRequestMessage(HttpMethod.Put, $"/api/products/{created!.Id}")
            {
            Content = JsonContent.Create(update, options: GetJsonOptions())
            };
        if (!string.IsNullOrEmpty(etag)) req.Headers.IfMatch.ParseAdd(etag);

        var putRes = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.NoContent, putRes.StatusCode);
        }

    [Fact]
    public async Task Delete_Product_Marks_Stock_Zero()
        {
        var client = _factory.CreateClient();
        var dto = new CreateProductDto("ToDelete", "d", "c", 3m, 2, null);
        var createRes = await client.PostAsJsonAsync("/api/products", dto);
        var created = await createRes.Content.ReadFromJsonAsync<Product>(GetJsonOptions());

        var delRes = await client.DeleteAsync($"/api/products/{created!.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delRes.StatusCode);

        var getRes = await client.GetAsync($"/api/products/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, getRes.StatusCode);
        var got = await getRes.Content.ReadFromJsonAsync<Product>(GetJsonOptions());
        Assert.Equal(0, got!.Stock);
        }

    [Fact]
    public async Task Export_Returns_Csv_File()
        {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/api/products/export");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var ct = res.Content.Headers.ContentType?.ToString() ?? string.Empty;
        Assert.Contains("text/csv", ct);
        var bytes = await res.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 0);
        // check BOM present
        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal(0xBB, bytes[1]);
        Assert.Equal(0xBF, bytes[2]);
        }

    private static JsonSerializerOptions GetJsonOptions() => new() { PropertyNameCaseInsensitive = true };
    }