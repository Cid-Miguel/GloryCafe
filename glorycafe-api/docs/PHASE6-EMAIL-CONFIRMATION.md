# Fase 6 — Email de confirmación al cliente

Sprint 2: cuando un cliente coloca una orden, ahora le llega un email
con su número de orden, los items, el total y la hora de pickup. La
implementación está abstraida detrás de `IEmailSender` y arranca por
default en modo "log" (imprime el email a consola), así una clonada
fresca corre end-to-end sin necesidad de cuenta externa.

> **Decisiones clave**
>
> - **Resend como proveedor real, abstracción genérica detrás**: la
>   cuenta gratis da 100 emails/día y la deliverability es fuerte para
>   transaccional. El `IEmailSender` es agnóstico — si mañana
>   queremos Postmark/SES, cambia la implementación, nada más.
> - **Default "log" en lugar de fallar sin config**: las dos
>   implementaciones se inyectan según `Email:Provider`. El default
>   "log" deja al desarrollador ver el email renderizado en consola
>   sin firmarse a nada.
> - **Best-effort, no bloqueante**: el envío corre adentro del
>   handler pero su falla no rompe la orden. El cliente ya ve su
>   número en el `OrderConfirm`; el email es bonus, así que un 5xx de
>   Resend o un timeout solo se loggea.
> - **Inline styles + tablas en el HTML**: Gmail/Outlook strippan
>   `<style>` y rompen flexbox. Tabla + inline es lo que llega
>   confiable a 99% de clientes de email.

---

## 1. Arquitectura

```
Application/
├── Common/
│   ├── Interfaces/
│   │   └── IEmailSender.cs          (interface + EmailMessage record)
│   └── Email/
│       └── OrderConfirmationEmailBuilder.cs   (renders HTML + text)
└── Orders/Commands/CreateOrder/
    └── CreateOrderCommandHandler.cs (calls _emailSender.SendAsync)

Infrastructure/
└── Email/
    ├── EmailSettings.cs             (Provider/ApiKey/FromAddress)
    ├── LoggingEmailSender.cs        (writes to ILogger)
    └── ResendEmailSender.cs         (POST https://api.resend.com/emails)
```

Application no toca HttpClient ni vendor SDKs — solo la interfaz y
el builder que arma `EmailMessage`. Infrastructure conoce a Resend,
sabe del envelope JSON, etc. Esto sigue Clean Architecture al pie de
la letra.

---

## 2. Cómo elegir el sender

```csharp
// Infrastructure/DependencyInjection.cs
var provider = configuration.GetValue<string>("Email:Provider")?
    .Trim().ToLowerInvariant();

if (provider == "resend")
    services.AddHttpClient<IEmailSender, ResendEmailSender>();
else
    services.AddSingleton<IEmailSender, LoggingEmailSender>();
```

Configuración base en `appsettings.json`:

```json
"Email": {
  "Provider": "log",
  "ApiKey": "",
  "FromAddress": "Glory Cafe <onboarding@resend.dev>"
}
```

Para activar Resend (en dev):

```powershell
cd src/GloryCafe.API
dotnet user-secrets set "Email:Provider" "resend"
dotnet user-secrets set "Email:ApiKey" "re_xxx_realapikey"
```

Para producción, las mismas keys pero como env vars
(`Email__Provider`, `Email__ApiKey`).

---

## 3. Plantilla del email

`OrderConfirmationEmailBuilder` arma dos versiones:

- **HTML**: tabla centrada de 560px, header espresso oscuro con el
  wordmark "GLORY CAFE", número de orden gigante (64px) en card
  terracotta-gradient, lista de items con qty/precio, total, nota
  de "payment pending", footer con dirección + ref id.
- **Text**: versión plana para clientes que no muestran HTML y para
  spam filters (un email solo-HTML scoreaba peor).

Los colores son los mismos del storefront — el cliente abre el email
y siente la misma marca.

---

## 4. Trigger en `CreateOrderCommandHandler`

```csharp
private async Task TrySendConfirmationEmailAsync(Order order, CancellationToken ct)
{
    if (string.IsNullOrWhiteSpace(order.CustomerEmail))
        return;  // checkout permite "phone XOR email", saltamos si no hay email

    try
    {
        var message = _emailBuilder.Build(order);
        await _emailSender.SendAsync(message, ct);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "Order {OrderId} confirmation email failed", order.Id);
        // best-effort: la orden ya está commiteada, no fallamos el request
    }
}
```

Se invoca **después** del commit de la transacción y de la
notificación SignalR, así si el email se demora 2 segundos la
respuesta HTTP al cliente y el beep al admin ya salieron.

---

## 5. Smoke-tests propuestos

| Caso | Esperado |
|---|---|
| `Email:Provider=log`, cliente da email, ordena | Backend imprime el HTML+text en consola, status 200 |
| `Email:Provider=log`, cliente NO da email, ordena | No se imprime nada (skip silencioso) |
| `Email:Provider=resend`, ApiKey faltante | Falla al arrancar con mensaje "Email:ApiKey is missing..." |
| `Email:Provider=resend`, ApiKey válido, cliente da email real | Email llega a la inbox, bonito |
| Resend devuelve 422 (from no verificado) | Log en consola, orden igual queda commiteada |

Para probar Resend live: cuenta gratis en resend.com, copiá el API
key, setealo en User Secrets, cambiá `Email:Provider` a `"resend"`,
ordená con tu propio email.

---

## 6. Lo que queda fuera

- **Plantilla CRM-style** con preview text optimizado, dark-mode
  styles, etc. — diminishing returns para una plantilla de
  confirmación.
- **Reintentos automáticos** si Resend falla. Polly + retry sería
  el siguiente paso natural cuando esto deje de ser best-effort.
- **Email al admin / cocina** cuando entra una orden. Hoy lo
  manejamos con SignalR + beep en la tablet, pero un email backup
  estaría bien para no perder órdenes si la tablet está apagada.
- **Re-envío manual** de la confirmación desde la dashboard admin
  ("el cliente dice que no le llegó"). Endpoint trivial pero no
  bloquea el demo.
- **Plantillas con Razor o React Email** para mantenibilidad. Por
  ahora un único template inline alcanza.
