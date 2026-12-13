using MySqlConnector;

namespace Alkobaronas.Models
{
    public record Naudotojas(
        uint Id, string Vardas, string Pavarde, string ElPastas,
        string SlaptazodisHash, string Role, bool Patvirtintas);

    public record Adresas(string Gatve, string PastoKodas, string Miestas);

    public class AccountModel
    {
        private readonly string _cs;

        public AccountModel(IConfiguration config)
        {
            _cs = config.GetConnectionString("Default")
                  ?? throw new InvalidOperationException("Missing ConnectionStrings:Default");
        }

        private async Task<MySqlConnection> OpenAsync()
        {
            var conn = new MySqlConnection(_cs);
            await conn.OpenAsync();
            return conn;
        }

        private static Naudotojas Map(MySqlDataReader r) => new(
            r.GetUInt32("id"),
            r.GetString("vardas"),
            r.GetString("pavarde"),
            r.GetString("el_pastas"),
            r.GetString("slaptazodis"),
            r.GetString("role"),
            r.GetString("paskyros_busena") == "patvirtinta");

        private const string SelectUser =
            "SELECT id, vardas, pavarde, el_pastas, slaptazodis, role, paskyros_busena FROM naudotojas ";

        public async Task<Naudotojas?> FindByEmailAsync(string email)
        {
            await using var conn = await OpenAsync();
            await using var cmd = new MySqlCommand(SelectUser + "WHERE el_pastas = @e", conn);
            cmd.Parameters.AddWithValue("@e", email);
            await using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? Map(r) : null;
        }

        public async Task<Naudotojas?> FindByIdAsync(uint id)
        {
            await using var conn = await OpenAsync();
            await using var cmd = new MySqlCommand(SelectUser + "WHERE id = @id", conn);
            cmd.Parameters.AddWithValue("@id", id);
            await using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? Map(r) : null;
        }

        /// <summary>Returns false if the e-mail is already taken.</summary>
        public async Task<bool> CreateUserAsync(string vardas, string pavarde, DateTime gimimoData,
                                                string email, string? phone, string passwordHash)
        {
            await using var conn = await OpenAsync();
            await using var cmd = new MySqlCommand(@"
                INSERT INTO naudotojas (vardas, pavarde, gimimo_data, el_pastas, slaptazodis, telefonas, role)
                VALUES (@v, @p, @g, @e, @h, @t, 'klientas')", conn);
            cmd.Parameters.AddWithValue("@v", vardas);
            cmd.Parameters.AddWithValue("@p", pavarde);
            cmd.Parameters.AddWithValue("@g", gimimoData.Date);
            cmd.Parameters.AddWithValue("@e", email);
            cmd.Parameters.AddWithValue("@h", passwordHash);
            cmd.Parameters.AddWithValue("@t", (object?)phone ?? DBNull.Value);
            try
            {
                await cmd.ExecuteNonQueryAsync();
                return true;
            }
            catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
            {
                return false;
            }
        }

        public async Task<Adresas?> GetAddressAsync(uint klientasId)
        {
            await using var conn = await OpenAsync();
            await using var cmd = new MySqlCommand(
                "SELECT pristatymo_adresas, pasto_kodas, miestas FROM klientas WHERE id = @id", conn);
            cmd.Parameters.AddWithValue("@id", klientasId);
            await using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync()
                ? new Adresas(r.GetString(0), r.GetString(1), r.GetString(2))
                : null;
        }

        // The `klientas` row doesn't exist until the user saves an address
        // (its columns are NOT NULL), so this is an upsert.
        public async Task UpsertAddressAsync(uint klientasId, string gatve, string pastoKodas, string miestas)
        {
            await using var conn = await OpenAsync();
            await using var cmd = new MySqlCommand(@"
                INSERT INTO klientas (id, pristatymo_adresas, pasto_kodas, miestas)
                VALUES (@id, @g, @p, @m)
                ON DUPLICATE KEY UPDATE
                    pristatymo_adresas = VALUES(pristatymo_adresas),
                    pasto_kodas        = VALUES(pasto_kodas),
                    miestas            = VALUES(miestas)", conn);
            cmd.Parameters.AddWithValue("@id", klientasId);
            cmd.Parameters.AddWithValue("@g", gatve);
            cmd.Parameters.AddWithValue("@p", pastoKodas);
            cmd.Parameters.AddWithValue("@m", miestas);
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task CreateVerificationTokenAsync(uint userId, string token, int validDays = 1)
        {
            await using var conn = await OpenAsync();
            await using var cmd = new MySqlCommand(@"
                INSERT INTO patvirtinimo_nuoroda (naudotojas_id, zetonas, sukurimo_data, galioja_iki)
                VALUES (@u, @z, CURRENT_DATE, DATE_ADD(CURRENT_DATE, INTERVAL @d DAY))", conn);
            cmd.Parameters.AddWithValue("@u", userId);
            cmd.Parameters.AddWithValue("@z", token);
            cmd.Parameters.AddWithValue("@d", validDays);
            await cmd.ExecuteNonQueryAsync();
        }

        /// <summary>Marks the token used and the account confirmed. False if token is invalid/expired/used.</summary>
        public async Task<bool> ConfirmTokenAsync(string token)
        {
            await using var conn = await OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();

            uint? userId = null;
            await using (var sel = new MySqlCommand(@"
                SELECT naudotojas_id FROM patvirtinimo_nuoroda
                WHERE zetonas = @z AND panaudota = FALSE AND galioja_iki >= CURRENT_DATE
                FOR UPDATE", conn, tx))
            {
                sel.Parameters.AddWithValue("@z", token);
                var o = await sel.ExecuteScalarAsync();
                if (o != null) userId = Convert.ToUInt32(o);
            }
            if (userId == null) { await tx.RollbackAsync(); return false; }

            await using (var u1 = new MySqlCommand(
                "UPDATE patvirtinimo_nuoroda SET panaudota = TRUE, panaudojimo_data = CURRENT_DATE WHERE zetonas = @z", conn, tx))
            {
                u1.Parameters.AddWithValue("@z", token);
                await u1.ExecuteNonQueryAsync();
            }
            await using (var u2 = new MySqlCommand(
                "UPDATE naudotojas SET paskyros_busena = 'patvirtinta' WHERE id = @id", conn, tx))
            {
                u2.Parameters.AddWithValue("@id", userId.Value);
                await u2.ExecuteNonQueryAsync();
            }
            await tx.CommitAsync();
            return true;
        }

        public async Task DeleteUserAsync(uint id)
        {
            await using var conn = await OpenAsync();
            await using var cmd = new MySqlCommand("DELETE FROM naudotojas WHERE id = @id", conn);
            cmd.Parameters.AddWithValue("@id", id);
            await cmd.ExecuteNonQueryAsync();
        }
    }
}