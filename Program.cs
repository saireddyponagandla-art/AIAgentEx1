using System.Text;
using System.Text.Json.Nodes;

namespace AIAgentEx1
{
    public class Program
    {

        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            builder.Services.AddHttpClient();


            builder.Services.AddControllers();

            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen();

            var app = builder.Build();

            string apiKey = builder.Configuration["Groq:ApiKey"] ?? throw new Exception("Groq API Key missing");

            // C# Tool: Get Order Status
            static string GetOrderStatus(int orderId)
            {
                return orderId switch
                {
                    101 => "Order 101 has been shipped.",
                    102 => "Order 102 is being processed.",
                    103 => "Order 103 has been delivered.",
                    _ => $"Order {orderId} was not found."
                };
            }

            // POST API
            app.MapPost("/ask", async (AskRequest request, IHttpClientFactory httpClientFactory) =>
            {
                var httpClient = httpClientFactory.CreateClient();

                httpClient.BaseAddress =
                    new Uri("https://api.groq.com/openai/v1/");

                httpClient.DefaultRequestHeaders.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue(
                        "Bearer", apiKey);

                // Conversation messages
                var messages = new JsonArray
{
        new JsonObject
        {
            ["role"] = "system",
            ["content"] =
                "You are a helpful AI assistant. " +
                "Use the GetOrderStatus tool when the user asks " +
                "about an order status. Do not invent order data."
        },
        new JsonObject
        {
            ["role"] = "user",
            ["content"] = request.Question
        }
};

                // Tool definition
                var tools = JsonNode.Parse("""
    [
      {
        "type": "function",
        "function": {
          "name": "GetOrderStatus",
          "description": "Get the status of an order using its order ID",
          "parameters": {
            "type": "object",
            "properties": {
              "orderId": {
                "type": "integer",
                "description": "The order ID"
              }
            },
            "required": ["orderId"]
          }
        }
      }
    ]
    """);

                // Agent execution loop
                for (int i = 0; i < 5; i++)
                {
                    var payload = new JsonObject
                    {
                        ["model"] = "openai/gpt-oss-120b",
                        ["messages"] = messages.DeepClone(),
                        ["tools"] = tools!.DeepClone(),
                        ["tool_choice"] = "auto"
                    };

                    var response = await httpClient.PostAsync(
                        "chat/completions",
                        new StringContent(
                            payload.ToJsonString(),
                            Encoding.UTF8,
                            "application/json"));

                    response.EnsureSuccessStatusCode();

                    var json = JsonNode.Parse(
                        await response.Content.ReadAsStringAsync())!;

                    var assistantMessage =
                        json["choices"]![0]!["message"]!;

                    // Does AI want to call a tool?
                    var toolCalls = assistantMessage["tool_calls"];

                    if (toolCalls == null)
                    {
                        string answer =
                            assistantMessage["content"]?.GetValue<string>()
                            ?? "No response generated.";

                        return Results.Ok(new { Answer = answer });
                    }

                    // Add AI tool-call message to conversation
                    messages.Add(assistantMessage.DeepClone());

                    // Execute requested tools
                    foreach (var toolCall in toolCalls.AsArray())
                    {
                        string functionName =
                            toolCall!["function"]!["name"]!.GetValue<string>();

                        string toolCallId =
                            toolCall["id"]!.GetValue<string>();

                        string arguments =
                            toolCall["function"]!["arguments"]!.GetValue<string>();

                        var args = JsonNode.Parse(arguments)!;

                        string toolResult;

                        // Execute our C# function
                        if (functionName == "GetOrderStatus")
                        {
                            int orderId =
                                args["orderId"]!.GetValue<int>();

                            toolResult = GetOrderStatus(orderId);
                        }
                        else
                        {
                            toolResult = "Unknown tool.";
                        }

                        // Send tool result back to AI
                        messages.Add(new JsonObject
                        {
                            ["role"] = "tool",
                            ["tool_call_id"] = toolCallId,
                            ["content"] = toolResult
                        });
                    }
                }

                return Results.Ok(new
                {
                    Answer = "Maximum tool execution steps reached."
                });
            });



            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }

            app.UseHttpsRedirection();

            app.UseAuthorization();


            app.MapControllers();

            app.Run();
        }
        public record AskRequest(string Question);


    }


   }
