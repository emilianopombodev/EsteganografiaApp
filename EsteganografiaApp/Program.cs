using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

// =====================================================================
//  CONFIGURACIÓN GLOBAL
// =====================================================================

// Paso a ejecutar:
//   1 = Ocultar: toma "imagenRaiz.*" + "TextoRaiz.txt" y genera "imagenCifrada.png"
//   2 = Leer:    toma "imagenCifrada.*" y muestra el mensaje oculto
int step = 2;

// Carpeta donde están los archivos. Vacío = carpeta raíz del proyecto
// (donde está el .csproj); si no se encuentra, la carpeta del ejecutable.
string carpetaRaiz = "";

// La clave NO se guarda en el código: el programa la pide por consola.
// En el paso 1 se usa para encriptar (AES-256) el mensaje antes de ocultarlo,
// y en el paso 2 hay que escribir la misma para poder leerlo.

const string NombreImagenRaiz = "imagenRaiz";
const string NombreTextoRaiz = "TextoRaiz";
const string NombreImagenCifrada = "imagenCifrada";

// =====================================================================

// Opcional: se puede pisar el paso desde la línea de comandos (dotnet run -- 2)
if (args.Length > 0 && int.TryParse(args[0], out int stepArg)) step = stepArg;

string carpeta = ResolverCarpeta(carpetaRaiz);
Console.WriteLine($"Carpeta de trabajo: {carpeta}");
Console.WriteLine($"Paso seleccionado: {step}");
Console.WriteLine();

if (!Directory.Exists(carpeta))
{
    Console.WriteLine("La carpeta configurada no existe. Revisá 'carpetaRaiz'.");
    return;
}

switch (step)
{
    case 1:
        PasoOcultar(carpeta);
        break;
    case 2:
        PasoLeer(carpeta);
        break;
    default:
        Console.WriteLine($"El paso {step} no existe. Usá step = 1 (ocultar) o step = 2 (leer).");
        break;
}

// =====================================================================
//  PASO 1: ocultar el texto dentro de la imagen
// =====================================================================
static void PasoOcultar(string carpeta)
{
    string? rutaImagen = BuscarPrimero(carpeta, NombreImagenRaiz, EsImagen);
    if (rutaImagen is null)
    {
        Console.WriteLine($"No se encontró ninguna imagen llamada '{NombreImagenRaiz}.<extensión>' en la carpeta.");
        Console.WriteLine("Poné, por ejemplo, 'imagenRaiz.png' o 'imagenRaiz.jpg' y volvé a ejecutar.");
        return;
    }

    string? rutaTexto = BuscarPrimero(carpeta, NombreTextoRaiz, _ => true);
    if (rutaTexto is null)
    {
        Console.WriteLine($"No se encontró el archivo de texto '{NombreTextoRaiz}' (por ejemplo 'TextoRaiz.txt').");
        return;
    }

    string mensaje = File.ReadAllText(rutaTexto);
    if (string.IsNullOrEmpty(mensaje))
    {
        Console.WriteLine($"El archivo '{Path.GetFileName(rutaTexto)}' está vacío: no hay nada para cifrar.");
        return;
    }

    Console.WriteLine($"Imagen encontrada: {Path.GetFileName(rutaImagen)}");
    Console.WriteLine($"Texto encontrado:  {Path.GetFileName(rutaTexto)} ({mensaje.Length} caracteres)");

    Pixeles? imagen = Pixeles.Cargar(rutaImagen);
    if (imagen is null) return;

    Console.WriteLine();
    string clave = PedirClave("Clave para encriptar: ");
    if (string.IsNullOrEmpty(clave))
    {
        Console.WriteLine("No escribiste ninguna clave: no se ocultó nada.");
        return;
    }
    if (PedirClave("Repetí la clave:      ") != clave)
    {
        Console.WriteLine("Las claves no coinciden: no se ocultó nada. Volvé a ejecutar.");
        return;
    }

    byte[] datos = Encriptar(Encoding.UTF8.GetBytes(mensaje), clave);

    byte[] paquete = Esteganografia.ArmarPaquete(datos, encriptado: true);
    long capacidad = Esteganografia.CapacidadBytes(imagen);
    if (paquete.Length > capacidad)
    {
        Console.WriteLine($"El mensaje es demasiado grande para esta imagen: necesita {paquete.Length} bytes y entran {capacidad}.");
        Console.WriteLine("Usá una imagen más grande o un texto más corto.");
        return;
    }

    Esteganografia.Escribir(imagen, paquete);

    // Siempre PNG: es sin pérdida. Un JPG destruiría los bits ocultos.
    string rutaSalida = Path.Combine(carpeta, NombreImagenCifrada + ".png");
    imagen.GuardarPng(rutaSalida);

    Console.WriteLine();
    Console.WriteLine($"Listo. Mensaje oculto en: {Path.GetFileName(rutaSalida)}");
    Console.WriteLine($"Uso de la imagen: {paquete.Length} de {capacidad} bytes disponibles.");
    Console.WriteLine("El mensaje quedó encriptado: solo se puede leer con la misma clave.");
}

// =====================================================================
//  PASO 2: leer el mensaje oculto en la imagen
// =====================================================================
static void PasoLeer(string carpeta)
{
    string? rutaImagen = BuscarPrimero(carpeta, NombreImagenCifrada, EsImagen);
    if (rutaImagen is null)
    {
        Console.WriteLine($"No se encontró ninguna imagen llamada '{NombreImagenCifrada}.<extensión>' en la carpeta.");
        Console.WriteLine("Ejecutá primero el paso 1 (step = 1) para generarla.");
        return;
    }

    Console.WriteLine($"Leyendo imagen: {Path.GetFileName(rutaImagen)}");

    Pixeles? imagen = Pixeles.Cargar(rutaImagen);
    if (imagen is null) return;

    var resultado = Esteganografia.Leer(imagen);
    if (resultado is null)
    {
        Console.WriteLine("Esta imagen no contiene ningún mensaje oculto (o se dañó, por ejemplo al guardarla como JPG).");
        return;
    }

    var (datos, encriptado) = resultado.Value;
    if (encriptado)
    {
        const int MaxIntentos = 3;
        byte[]? descifrado = null;
        Console.WriteLine();
        for (int intento = 1; intento <= MaxIntentos && descifrado is null; intento++)
        {
            string clave = PedirClave("Clave: ");
            try
            {
                descifrado = Desencriptar(datos, clave);
            }
            catch (CryptographicException)
            {
                int quedan = MaxIntentos - intento;
                Console.WriteLine(quedan > 0
                    ? $"Clave incorrecta. Te quedan {quedan} intento(s)."
                    : "Clave incorrecta. Se acabaron los intentos.");
            }
        }
        if (descifrado is null) return;
        datos = descifrado;
    }

    Console.WriteLine();
    Console.WriteLine("Mensaje oculto:");
    Console.WriteLine("----------------------------------------");
    Console.WriteLine(Encoding.UTF8.GetString(datos));
    Console.WriteLine("----------------------------------------");
}

// =====================================================================
//  Utilidades
// =====================================================================
static string ResolverCarpeta(string configurada)
{
    if (!string.IsNullOrWhiteSpace(configurada)) return configurada;

    // Sube desde bin/Debug/netX hasta encontrar la carpeta del proyecto.
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null)
    {
        if (dir.GetFiles("*.csproj").Length > 0) return dir.FullName;
        dir = dir.Parent;
    }
    return AppContext.BaseDirectory;
}

static string? BuscarPrimero(string carpeta, string nombre, Func<string, bool> filtro) =>
    Directory.EnumerateFiles(carpeta, nombre + ".*")
        .Where(f => Path.GetFileNameWithoutExtension(f).Equals(nombre, StringComparison.OrdinalIgnoreCase))
        .Where(filtro)
        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
        .FirstOrDefault();

static bool EsImagen(string ruta) =>
    Path.GetExtension(ruta).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".tif" or ".tiff";

// Pide la clave por consola sin mostrar lo que se escribe (muestra '*').
static string PedirClave(string texto)
{
    Console.Write(texto);
    if (Console.IsInputRedirected) return Console.ReadLine() ?? "";

    var sb = new StringBuilder();
    while (true)
    {
        var tecla = Console.ReadKey(intercept: true);
        if (tecla.Key == ConsoleKey.Enter) break;
        if (tecla.Key == ConsoleKey.Backspace)
        {
            if (sb.Length > 0) { sb.Length--; Console.Write("\b \b"); }
        }
        else if (!char.IsControl(tecla.KeyChar))
        {
            sb.Append(tecla.KeyChar);
            Console.Write('*');
        }
    }
    Console.WriteLine();
    return sb.ToString();
}

// AES-256-GCM. La clave se deriva con PBKDF2 (lento a propósito para
// dificultar probar claves por fuerza bruta). Formato: sal(16) + nonce(12) + tag(16) + cifrado.
// GCM detecta siempre una clave incorrecta o datos alterados.
const int Iteraciones = 200_000;

static byte[] Encriptar(byte[] datos, string clave)
{
    byte[] sal = RandomNumberGenerator.GetBytes(16);
    byte[] nonce = RandomNumberGenerator.GetBytes(12);
    byte[] tag = new byte[16];
    byte[] cifrado = new byte[datos.Length];
    byte[] llave = Rfc2898DeriveBytes.Pbkdf2(clave, sal, Iteraciones, HashAlgorithmName.SHA256, 32);
    using var aes = new AesGcm(llave, 16);
    aes.Encrypt(nonce, datos, cifrado, tag);
    return [.. sal, .. nonce, .. tag, .. cifrado];
}

static byte[] Desencriptar(byte[] datos, string clave)
{
    if (datos.Length < 44) throw new CryptographicException();
    byte[] sal = datos[..16];
    byte[] nonce = datos[16..28];
    byte[] tag = datos[28..44];
    byte[] cifrado = datos[44..];
    byte[] plano = new byte[cifrado.Length];
    byte[] llave = Rfc2898DeriveBytes.Pbkdf2(clave, sal, Iteraciones, HashAlgorithmName.SHA256, 32);
    using var aes = new AesGcm(llave, 16);
    aes.Decrypt(nonce, cifrado, tag, plano);
    return plano;
}

// =====================================================================
//  Imagen como arreglo de bytes BGRA (4 bytes por píxel)
// =====================================================================
sealed class Pixeles
{
    public int Ancho { get; }
    public int Alto { get; }
    public byte[] Bgra { get; }

    private Pixeles(int ancho, int alto, byte[] bgra) { Ancho = ancho; Alto = alto; Bgra = bgra; }

    public static Pixeles? Cargar(string ruta)
    {
        string? formatoNoSoportado = DetectarFormatoNoSoportado(ruta);
        if (formatoNoSoportado is not null)
        {
            Console.WriteLine($"La imagen '{Path.GetFileName(ruta)}' en realidad es {formatoNoSoportado}, aunque tenga otra extensión.");
            Console.WriteLine("Ese formato no se puede leer. Abrila con Paint y usá 'Guardar como' PNG o JPG.");
            return null;
        }

        try
        {
            using var original = new Bitmap(ruta);
            using var bmp = new Bitmap(original.Width, original.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
                g.DrawImage(original, new Rectangle(0, 0, original.Width, original.Height));

            var datos = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var bytes = new byte[bmp.Width * bmp.Height * 4];
                for (int y = 0; y < bmp.Height; y++)
                    Marshal.Copy(datos.Scan0 + y * datos.Stride, bytes, y * bmp.Width * 4, bmp.Width * 4);
                return new Pixeles(bmp.Width, bmp.Height, bytes);
            }
            finally { bmp.UnlockBits(datos); }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"No se pudo abrir la imagen: {ex.Message}");
            return null;
        }
    }

    // Mira los primeros bytes del archivo para saber su formato real.
    private static string? DetectarFormatoNoSoportado(string ruta)
    {
        byte[] cab = new byte[12];
        using (var fs = File.OpenRead(ruta)) fs.ReadExactly(cab, 0, (int)Math.Min(12, fs.Length));

        string ascii = Encoding.ASCII.GetString(cab);
        if (ascii.StartsWith("RIFF") && ascii[8..12] == "WEBP") return "WebP";
        if (ascii[4..8] == "ftyp")
            return ascii[8..12] is "avif" or "avis" ? "AVIF" : "HEIC/HEIF";
        return null;
    }

    public void GuardarPng(string ruta)
    {
        using var bmp = new Bitmap(Ancho, Alto, PixelFormat.Format32bppArgb);
        var datos = bmp.LockBits(new Rectangle(0, 0, Ancho, Alto), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < Alto; y++)
                Marshal.Copy(Bgra, y * Ancho * 4, datos.Scan0 + y * datos.Stride, Ancho * 4);
        }
        finally { bmp.UnlockBits(datos); }
        bmp.Save(ruta, ImageFormat.Png);
    }
}

// =====================================================================
//  Esteganografía LSB: guarda 1 bit en el bit menos significativo de
//  cada canal de color (B, G, R) de cada píxel; el cambio es invisible.
//  Formato: "STG1" + 1 byte de flags + 4 bytes de largo + datos.
// =====================================================================
static class Esteganografia
{
    private static readonly byte[] Firma = "STG1"u8.ToArray();
    private const int Cabecera = 4 + 1 + 4;

    public static long CapacidadBytes(Pixeles img) => (long)img.Ancho * img.Alto * 3 / 8;

    // Índice en el arreglo BGRA del n-ésimo canal de color (salta el alfa).
    private static long Canal(long n) => n / 3 * 4 + n % 3;

    public static byte[] ArmarPaquete(byte[] datos, bool encriptado)
    {
        var paquete = new byte[Cabecera + datos.Length];
        Firma.CopyTo(paquete, 0);
        paquete[4] = (byte)(encriptado ? 1 : 0);
        BitConverter.GetBytes(datos.Length).CopyTo(paquete, 5);
        datos.CopyTo(paquete, Cabecera);
        return paquete;
    }

    public static void Escribir(Pixeles img, byte[] paquete)
    {
        byte[] px = img.Bgra;
        for (long bit = 0; bit < (long)paquete.Length * 8; bit++)
        {
            int valor = (paquete[bit / 8] >> (7 - (int)(bit % 8))) & 1;
            long i = Canal(bit);
            px[i] = (byte)((px[i] & 0xFE) | valor);
        }
    }

    public static (byte[] Datos, bool Encriptado)? Leer(Pixeles img)
    {
        long capacidad = CapacidadBytes(img);
        if (capacidad < Cabecera) return null;

        byte[] cabecera = LeerBytes(img, 0, Cabecera);
        if (!cabecera.AsSpan(0, 4).SequenceEqual(Firma)) return null;

        bool encriptado = (cabecera[4] & 1) == 1;
        int largo = BitConverter.ToInt32(cabecera, 5);
        if (largo < 0 || Cabecera + (long)largo > capacidad) return null;

        return (LeerBytes(img, Cabecera, largo), encriptado);
    }

    private static byte[] LeerBytes(Pixeles img, long desdeByte, int cantidad)
    {
        byte[] px = img.Bgra;
        var salida = new byte[cantidad];
        for (long b = 0; b < (long)cantidad * 8; b++)
        {
            long bit = desdeByte * 8 + b;
            if ((px[Canal(bit)] & 1) == 1) salida[b / 8] |= (byte)(1 << (7 - (int)(b % 8)));
        }
        return salida;
    }
}
