using CosmosMonitor.Domain.Alerts;
using CosmosMonitor.Domain.Resources;
using CosmosMonitor.Domain.Users;

namespace CosmosMonitor.UnitTests.Domain;

public class AlertsAndUsersTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 19, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(AlertPriority.Low, AlertColor.Yellow, 300, false, false)]
    [InlineData(AlertPriority.Medium, AlertColor.Orange, 120, true, false)]
    [InlineData(AlertPriority.High, AlertColor.Red, 30, true, true)]
    [InlineData(AlertPriority.Critical, AlertColor.DarkRed, 15, true, true)]
    public void Cada_prioridad_tiene_su_color_espera_y_aviso(AlertPriority priority, AlertColor color, int seconds, bool desktop, bool sound)
    {
        var policy = AlertPolicy.For(priority);

        Assert.Equal(color, policy.Color);
        Assert.Equal(TimeSpan.FromSeconds(seconds), policy.AlertAfter);
        Assert.Equal(desktop, policy.DesktopNotification);
        Assert.Equal(sound, policy.Sound);
        Assert.Equal(priority == AlertPriority.Critical, policy.RepeatUntilAcknowledged);
    }

    [Fact]
    public void Campana_apagada_o_silenciada_no_avisa()
    {
        Assert.False(new ResourceAlerting(BellEnabled: false).ShouldNotify(Now));
        Assert.False(new ResourceAlerting(BellEnabled: true, MutedUntil: Now.AddHours(1)).ShouldNotify(Now));
        Assert.True(new ResourceAlerting(BellEnabled: true, MutedUntil: Now.AddHours(-1)).ShouldNotify(Now));
        Assert.True(new ResourceAlerting(BellEnabled: true).ShouldNotify(Now));
    }

    [Fact]
    public void Por_defecto_todo_entra_en_modo_observacion()
    {
        Assert.False(ResourceAlerting.Default.BellEnabled);
        Assert.Equal(AlertPriority.Medium, ResourceAlerting.Default.Priority);
    }

    [Fact]
    public void Nota_demasiado_larga_se_rechaza()
    {
        Assert.Throws<ArgumentException>(() => new ResourceAlerting(OnCallNote: new string('x', 501)).Validated());
    }

    [Fact]
    public void Alerta_se_marca_enterado_una_vez_y_luego_se_resuelve()
    {
        var alert = new Alert(1, 1, 1, AlertPriority.High, "Título", "Mensaje", Now);

        alert.Acknowledge("admin", Now.AddMinutes(1));
        alert.Acknowledge("otro", Now.AddMinutes(2));
        alert.Resolve(Now.AddMinutes(5));

        Assert.Equal("admin", alert.AcknowledgedBy);
        Assert.Equal(Now.AddMinutes(1), alert.AcknowledgedAt);
        Assert.True(alert.IsResolved);
    }

    [Fact]
    public void Un_servidor_no_puede_tener_servidor_padre()
    {
        Assert.Throws<ArgumentException>(() =>
            new Resource(0, "SRV", "10.0.0.1", ResourceKind.Server, [CosmosMonitor.Domain.Probes.ProbeDefinition.Icmp()], parentId: 5));
    }

    [Fact]
    public void Cinco_intentos_fallidos_bloquean_la_cuenta_15_minutos()
    {
        var user = new User(1, "felix", "hash", UserRole.Admin, Now);

        for (var i = 0; i < 4; i++)
            user.RegisterFailedLogin(Now);
        Assert.False(user.IsLocked(Now));

        user.RegisterFailedLogin(Now);
        Assert.True(user.IsLocked(Now));
        Assert.True(user.IsLocked(Now.AddMinutes(14)));
        Assert.False(user.IsLocked(Now.AddMinutes(16)));
    }

    [Fact]
    public void Login_correcto_reinicia_los_intentos()
    {
        var user = new User(1, "felix", "hash", UserRole.Admin, Now);
        user.RegisterFailedLogin(Now);
        user.RegisterFailedLogin(Now);

        user.RegisterSuccessfulLogin(Now);

        Assert.Equal(0, user.FailedAttempts);
        Assert.Equal(Now, user.LastLoginAt);
    }

    [Theory]
    [InlineData("corta1", "al menos")]
    [InlineData("solamenteletras", "letras y números")]
    [InlineData("1234567890123", "letras y números")]
    [InlineData("felix2026segura", "nombre de usuario")]
    public void Contrasenas_debiles_se_rechazan(string password, string expected)
    {
        Assert.Contains(expected, User.ValidatePassword(password, "felix"));
    }

    [Fact]
    public void Contrasena_aceptable()
    {
        Assert.Null(User.ValidatePassword("Cosmos-Monitor-2026", "felix"));
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("con espacio")]
    [InlineData("usuario<script>")]
    public void Usuarios_invalidos_se_rechazan(string username)
    {
        Assert.Throws<ArgumentException>(() => User.NormalizeUsername(username));
    }

    [Theory]
    [InlineData("admin.cosmos@gmail.com")]
    [InlineData("Admin.Cosmos@Gmail.com")]
    [InlineData("soporte+cosmos@empresa.com.do")]
    public void Se_acepta_un_correo_como_usuario(string email)
    {
        Assert.Equal(email.ToLowerInvariant(), User.NormalizeUsername(email));
    }

    [Theory]
    [InlineData("admin@")]
    [InlineData("@gmail.com")]
    [InlineData("admin@gmail")]
    [InlineData("a@b@gmail.com")]
    [InlineData("admin@.gmail.com")]
    [InlineData("admin@gmail..com")]
    [InlineData("admin+cosmos")]
    public void Correos_mal_formados_se_rechazan(string email)
    {
        Assert.Throws<ArgumentException>(() => User.NormalizeUsername(email));
    }

    [Fact]
    public void Con_correo_la_contrasena_no_puede_contener_la_parte_antes_de_la_arroba()
    {
        Assert.Null(User.ValidatePassword("Admin123@!", "admin.cosmos@gmail.com"));
        Assert.Contains("nombre de usuario", User.ValidatePassword("Admin123@!", "admin@gmail.com"));
    }

    [Fact]
    public void Usuario_se_guarda_en_minusculas()
    {
        Assert.Equal("felix.admin", User.NormalizeUsername("  Felix.Admin "));
    }
}
