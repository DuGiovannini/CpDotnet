using System.Text.Json;
using System.Text.Json.Serialization; // Necessário para JsonContent
using HashtagGeneratorApi; 
using Microsoft.AspNetCore.OpenApi; // Necessário para o .WithOpenApi()

var builder = WebApplication.CreateBuilder(args);

// Adicionar serviços ao contêiner.
builder.Services.AddEndpointsApiExplorer();
// Swashbuckle.AspNetCore fornece AddSwaggerGen e UseSwagger
builder.Services.AddSwaggerGen(); 

// 1. Configurar o HttpClient para chamadas externas
builder.Services.AddHttpClient();

// 2. Definir a URL do Ollama e o modelo
const string OllamaUrl = "http://localhost:11434/api/generate";
const string ModelName = "phi3:mini"; // Seu modelo baixado

var app = builder.Build();

// Configurar o pipeline de requisições HTTP.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// 3. O Endpoint da Minimal API: POST /hashtags
app.MapPost("/hashtags", async (HashtagRequest request, IHttpClientFactory httpClientFactory, ILogger<Program> logger) =>
{
    // Validação básica
    if (string.IsNullOrWhiteSpace(request.Text))
    {
        return Results.BadRequest("O campo 'Text' é obrigatório.");
    }
    
    var httpClient = httpClientFactory.CreateClient();

    var jsonSchema = @"{
    ""type"": ""object"",
    ""properties"": {
        ""hashtags"": {
        ""type"": ""array"",
        ""description"": ""Lista de todas as hashtags geradas. CADA ITEM DEVE COMEÇAR COM #."",
        ""items"": {
            ""type"": ""string""
        }
        }
    },
    ""required"": [""hashtags""]
    }";

    // 2. Construção do NOVO Prompt (Instrução muito direta)
    var prompt = $@"
        Gere exatamente {request.Count} hashtags otimizadas e relevantes para o texto: '{request.Text}'.
        INSTRUÇÃO CRÍTICA: Sua resposta deve ser APENAS o JSON. 
        O array 'hashtags' deve conter apenas as strings das hashtags, cada uma começando com '#'. 
        Não adicione texto, introdução, nem blocos de código (```json). APENAS o JSON final.
    ";

    // 3. Objeto de requisição para o Ollama
    var ollamaRequest = new
    {
        model = ModelName, // O modelo que baixamos ("llama3.2:3b")
        prompt = prompt,
        stream = false, // Resposta completa de uma vez
        format = "json", // Garante que a saída do LLM seja JSON
        options = new 
        {
            temperature = 0.7 // Temperatura para criatividade
        },
        // O Structured Output via JSON Schema
        response = new 
        {
            schema = jsonSchema
        }
    };
    
    // 4. Envio da Requisição
    // JsonContent.Create precisa do using System.Net.Http.Json; mas geralmente está implícito.
    var jsonContent = System.Net.Http.Json.JsonContent.Create(ollamaRequest);
    
    logger.LogInformation("Enviando requisição ao Ollama para o texto: '{Text}'", request.Text);

    var response = await httpClient.PostAsync(OllamaUrl, jsonContent);

    // 5. Processamento da Resposta
    if (!response.IsSuccessStatusCode)
    {
        var errorContent = await response.Content.ReadAsStringAsync();
        logger.LogError("Erro Ollama: Status: {Status}, Content: {Content}", response.StatusCode, errorContent);
        return Results.Content(
            $"Erro ao comunicar com Ollama: {response.ReasonPhrase}. Verifique se o Ollama está rodando e o modelo '{ModelName}' está disponível. Detalhes: {errorContent}", 
            statusCode: (int)response.StatusCode
        );
    }
    
    // 6. Desserialização da Resposta Ollama (o JSON que contém o JSON gerado pelo LLM)
    var ollamaResponseString = await response.Content.ReadAsStringAsync();
    
    using var jsonDocument = JsonDocument.Parse(ollamaResponseString);
    
    // O Ollama retorna um JSON com a chave "response" que contém a string JSON gerada pelo LLM.
    if (!jsonDocument.RootElement.TryGetProperty("response", out var responseElement) || responseElement.ValueKind != JsonValueKind.String)
    {
        logger.LogError("Resposta do Ollama não possui a propriedade 'response' esperada. Resposta bruta: {Response}", ollamaResponseString);
        return Results.Problem("Resposta inesperada do Ollama ou falha na comunicação.");
    }

   var llmOutputJson = responseElement.GetString();
    
    // 7. Desserialização direta para o record com a chave 'hashtags'
    OllamaStructuredResponse finalResponse;
    try
    {
        // Tenta desserializar diretamente. 
        finalResponse = System.Text.Json.JsonSerializer.Deserialize<OllamaStructuredResponse>(llmOutputJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    }
    catch (Exception ex)
    {
        // Se falhar, é porque o JSON está malformado.
        logger.LogError(ex, "Falha ao desserializar o JSON da IA. JSON recebido: {Json}", llmOutputJson);
        return Results.Problem($"O modelo de IA retornou um JSON malformado. JSON Bruto: {llmOutputJson.Substring(0, Math.Min(llmOutputJson.Length, 150))}...");
    }

    // 8. Retorno da resposta da nossa API
    if (finalResponse?.hashtags == null || finalResponse.hashtags.Count == 0)
    {
        return Results.Problem("O modelo de IA não conseguiu retornar hashtags ou o array estava vazio.");
    }
    
    logger.LogInformation("Hashtags geradas: {Hashtags}", string.Join(", ", finalResponse.hashtags));
    
    var result = new HashtagResponse(finalResponse.hashtags);
    return Results.Ok(result);

}) 
.WithName("GenerateHashtags")
.WithOpenApi();

app.Run();