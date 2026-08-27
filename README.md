# apiCrud — CRUD de User (estudo)

API REST em **ASP.NET Core (.NET 10)** com **Entity Framework Core + SQL Server**, organizada em
camadas: **Controller → Service → Repository → DbContext → Banco**.

Este documento explica cada peça, *por que* ela existe, e os erros que apareceram durante a
construção (eles ensinam tanto quanto o código certo).

---

## 1. A ideia de arquitetura em camadas

Cada camada só conversa com a vizinha e tem **uma responsabilidade**:

```
HTTP  ──►  Controller  ──►  Service  ──►  Repository  ──►  DbContext  ──►  SQL Server
(rota)     (traduz HTTP)   (regra +      (fala com o      (mapeia
                            mapeia DTO)   banco via EF)     objeto↔tabela)
```

**Por quê separar?**
- **Testável**: dá pra testar o Service sem subir banco (troca o Repository por um falso).
- **Trocável**: se amanhã trocar SQL Server por Postgres, só o Repository muda.
- **Sem vazar detalhe**: o Controller não sabe o que é EF; o banco não sabe o que é HTTP.

Num CRUD pequeno isso parece "demais", mas é o padrão que você vai reencontrar em projetos reais —
por isso o exercício usa ele.

---

## 2. As entidades e os DTOs

### `Models/User.cs` — a entidade
É o objeto que **o banco entende**. Vira uma tabela `Users` com colunas `Id, Name, Email, Password`.

```csharp
public class User
{
    public int Id { get; set; }        // chave primária (o EF entende "Id" por convenção)
    public string Name { get; set; }
    public string Email { get; set; }
    public string Password { get; set; }
}
```

> ⚠️ **Warning CS8618** que aparece no build: como as strings são não-anuláveis mas não têm valor no
> construtor, o compilador avisa. Não quebra nada. Se quiser silenciar: `public string Name { get; set; } = string.Empty;`
> ou marcar `required`.

### `DTOs/` — os contratos da API
**DTO = Data Transfer Object.** É o formato que **entra e sai pela API**, separado da entidade.

| Arquivo | Uso | Campos |
|---|---|---|
| `CreateUserDto` | corpo do **POST** | Name, Email, Password |
| `UpdateUserDto` | corpo do **PUT** | Name, Email, Password |
| `UserResponseDto` | o que a API **devolve** | Id, Name, Email |

**Por que não devolver a entidade `User` direto?**
- **Segurança**: você controla o que sai. Repare que o `UserResponseDto` **não tem `Password`** — a
  senha nunca sai pela API, mesmo estando na tabela.
- **Estabilidade**: mudar a tabela não quebra quem consome a API.
- **Entrada**: no POST você não quer que o cliente mande `Id` — o DTO de criação simplesmente não tem esse campo.

---

## 3. Repository — a camada que fala com o banco

### `Interface/IUserRepository.cs` — o contrato
Diz **o que** dá pra fazer com `User`, sem dizer *como*:

```csharp
Task<IEnumerable<User>> GetAllAsync();
Task<User?> GetByIdAsync(int id);
Task<User> AddAsync(User user);
Task UpdateAsync(User user);
Task DeleteAsync(User user);
```

### `Repositories/UserRepository.cs` — a implementação
Recebe o `AppDbContext` **injetado** e usa o EF Core:

```csharp
public async Task<IEnumerable<User>> GetAllAsync() => await _context.Users.ToListAsync();
public async Task<User?>          GetByIdAsync(int id) => await _context.Users.FindAsync(id);
public async Task<User>           AddAsync(User u) { await _context.Users.AddAsync(u); await _context.SaveChangesAsync(); return u; }
public async Task                 UpdateAsync(User u) { _context.Users.Update(u); await _context.SaveChangesAsync(); }
public async Task                 DeleteAsync(User u) { _context.Users.Remove(u); await _context.SaveChangesAsync(); }
```

**Detalhe importante:** `AddAsync/Update/Remove` só marcam a intenção **em memória**. Nada vai pro
banco até `SaveChangesAsync()`. É esse método que dispara o `INSERT/UPDATE/DELETE`.

> 🐞 **Erro real deste projeto:** a interface declarava `UserAsync(User)` mas a classe implementava
> `AddAsync(User)`. Resultado: *"UserRepository não implementa membro de interface IUserRepository.UserAsync"*.
> Uma classe que diz `: IUserRepository` **obrigatoriamente** precisa ter todos os métodos do
> contrato, com nome e assinatura idênticos. A correção foi alinhar o nome na interface para `AddAsync`.

---

## 4. Service — regra de negócio + tradução DTO ↔ entidade

### `Interface/IUserService.cs`
```csharp
Task<IEnumerable<UserResponseDto>> GetAllAsync();
Task<UserResponseDto?>             GetByIdAsync(int id);
Task<UserResponseDto>              CreateAsync(CreateUserDto dto);
Task<bool>                         UpdateAsync(int id, UpdateUserDto dto);
Task<bool>                         DeleteAsync(int id);
```

Note a diferença pro Repository: o Service trabalha com **DTOs**, o Repository com **entidades**. O
Service é a fronteira onde um vira o outro.

**Por que `UpdateAsync/DeleteAsync` retornam `bool`?** Para o Controller saber se o registro existia.
`true` = achou e alterou → `204`. `false` = não existe → `404`. Assim a regra "existe ou não" mora no
Service, e o Controller só traduz pra HTTP.

### `Services/UserService.cs`
O coração é o mapeamento manual:

```csharp
// entrada: DTO → entidade (para gravar)
var user = new User { Name = dto.Name, Email = dto.Email, Password = dto.Password };

// saída: entidade → DTO (para responder)
private static UserResponseDto Map(User u) => new() { Name = u.Name, Email = u.Email, Password = u.Password };
```

E o padrão "busca antes de alterar":

```csharp
var user = await _repository.GetByIdAsync(id);
if (user is null) return false;   // não existe → o Controller devolve 404
// ... altera campos ...
await _repository.UpdateAsync(user);
return true;
```

> Aqui o mapeamento é **manual** de propósito (didático). Em projetos grandes usa-se AutoMapper/Mapster
> pra não escrever isso à mão — mas entender o mapeamento manual primeiro é o que importa.

---

## 5. Controller — a porta HTTP

### `Controllers/userController.cs`
```csharp
[ApiController]
[Route("api/[controller]")]   // [controller] vira "user" (tira o sufixo "Controller")
public class userController : ControllerBase
```

- **`[ApiController]`**: liga comportamentos automáticos (valida o modelo, lê o corpo JSON sozinho, etc.).
- **`ControllerBase`**: base de API sem views (não é MVC com HTML). Dá `Ok()`, `NotFound()`, `Created()`...
- **`[Route("api/[controller]")]`**: define a URL base → **`/api/user`**.

Cada endpoint só faz: chama o Service e **traduz o resultado em status HTTP**:

| Método | Rota | Sucesso | Falha |
|---|---|---|---|
| `GetAll` | `GET /api/user` | 200 + lista | — |
| `GetById` | `GET /api/user/{id}` | 200 + objeto | 404 |
| `Create` | `POST /api/user` | 201 | — |
| `Update` | `PUT /api/user/{id}` | 204 | 404 |
| `Delete` | `DELETE /api/user/{id}` | 204 | 404 |

**Por que esses status?** É a convenção REST: `200 OK` (tem corpo), `201 Created` (criou),
`204 No Content` (deu certo, nada a devolver), `404 Not Found` (não existe).

---

## 6. Injeção de Dependência — `Program.cs`

Ninguém dá `new UserRepository()`. Você **registra** as interfaces e o ASP.NET Core monta a cadeia
(`Controller` pede `IUserService` → ele pede `IUserRepository` → ele pede `AppDbContext`).

```csharp
builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlServer(
    builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddControllers();
builder.Services.AddOpenApi();                                  // gera o documento OpenAPI
builder.Services.AddScoped<IUserRepository, UserRepository>();  // "quando pedirem IUserRepository, entregue UserRepository"
builder.Services.AddScoped<IUserService, UserService>();
```

**Por que `AddScoped`?** Cria **uma instância por requisição HTTP**. É o certo pra coisas que usam o
`DbContext` (que não é thread-safe e deve viver só durante a requisição). As outras opções seriam
`Singleton` (uma pra app inteira) e `Transient` (uma nova a cada uso) — ambas erradas aqui.

> 🐞 **Erro real deste projeto:** *"Unable to resolve service for type DbContextOptions... while
> attempting to activate AppDbContext"*. Isso acontece quando o `AppDbContext` não está registrado
> corretamente com `AddDbContext` / connection string. O contêiner de DI não sabia como construir o
> contexto. Registrar direito resolveu.

---

## 7. Banco de dados — EF Core

### `Data/AppDbContext.cs`
```csharp
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
    public DbSet<User> Users { get; set; }   // <- vira a tabela "Users"
}
```

O construtor recebe `DbContextOptions` (a connection string, o provedor SQL Server) — quem preenche
isso é o `AddDbContext` lá no `Program.cs`.

### `appsettings.json` — a connection string
```json
"ConnectionStrings": {
  "DefaultConnection": "Server=(localdb)\\MSSQLLocalDB;Database=apiCrud;Trusted_Connection=True;TrustServerCertificate=True"
}
```

### `Migrations/` — versionamento do schema
Uma **migration** é o "diff" do banco em código. `InitialCreate` descreve como criar a tabela `Users`.

```bash
dotnet ef migrations add NomeDaMigration   # gera o código do diff
dotnet ef database update                  # aplica no banco
```

> 🐞 **Erro real deste projeto:** *"Unable to create a 'DbContext' of type 'AppDbContext'"* ao rodar o
> `ef migrations`. O `dotnet ef` cria o contexto em *design time* e precisa conseguir resolvê-lo — se
> o `Program.cs` / registro do contexto estiver quebrado, a migration falha antes de tocar no banco.

---

## 8. Swagger (documentação interativa)

No .NET 10 o `AddOpenApi()` + `MapOpenApi()` já **geram o documento** OpenAPI em `/openapi/v1.json`,
mas **não** vêm com tela. A UI foi adicionada com o pacote `Swashbuckle.AspNetCore.SwaggerUI`
apontando pro documento que já existe:

```csharp
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();                                                          // o JSON
    app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "v1"));        // a tela
}
```

**Por que só o pacote da UI, e não o Swashbuckle inteiro?** Porque o gerador do documento já é nativo
do .NET 10. Instalar o `AddSwaggerGen` completo seria gerar o mesmo doc duas vezes. Reaproveitar o que
já existe = menos dependência.

Acesse em **`/swagger`** com a app rodando.

---

## 9. Como rodar

```bash
dotnet ef database update   # cria o banco a partir das migrations (1ª vez)
dotnet run                  # sobe a API
```

Abra **`https://localhost:<porta>/swagger`** e teste os 5 endpoints (criar → listar → buscar →
atualizar → deletar).

---

## 10. Resumo dos "porquês"

| Decisão | Por quê |
|---|---|
| Camadas (Controller/Service/Repository) | responsabilidade única, testável, trocável |
| DTO ≠ entidade | segurança + estabilidade do contrato da API |
| `async/await` + `...Async` | não travar a thread enquanto espera o banco/IO |
| `SaveChangesAsync()` | é ele que efetiva a gravação no banco |
| Interface + `AddScoped` | injeção de dependência; 1 instância por requisição |
| Service devolve `bool` no update/delete | Controller traduz em 204 vs 404 |
| Swagger só com a UI | o doc OpenAPI já é nativo no .NET 10 |

### Pontos pra revisitar depois (não feitos de propósito)
- Warnings CS8618 no `User` — resolver com `= string.Empty;` ou `required`.
- Sem validação de entrada (ex.: email válido, campos obrigatórios) — próximo passo natural.
