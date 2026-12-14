# Compliance and retention note

**Project:** FacialAttendance — biometric attendance
**Status:** Engineering implementation note — **not legal advice**. Requires
legal/privacy sign-off before production.

---

## 1. Biometric data processed

| Data | Storage | Purpose |
|------|---------|---------|
| Face template (100×100 grayscale JPEG crop) | `Emp_Registation.ImageData` (`varbinary(max)`) | LBPH recognition (training and matching) |
| Match metadata (distance, vote %, liveness flag, result) | `Face_Scan_Log` | audit, troubleshooting, threshold calibration |
| Attendance event | `Attendance` | attendance record |
| Operator identity | `Users` (read only) | who performed the scan |

Camera frames are **not** persisted. Only the 100×100 enrolment crop that is
used as a template is stored, and only for enrolled employees.

Biometric data is **special-category** personal data under GDPR Art. 9 and
regulated biometric data under US state laws such as **BIPA** (740 ILCS 14) and
the Washington Biometric Privacy law. Attendance data may also be employee
personal data subject to local labour law.

---

## 2. Obligations to confirm with the owner

1. **Lawful basis.** Employee consent is often not freely given in an
   employment relationship; a documented legal basis and, where required,
   consultation with employee representatives is needed.
2. **Notice.** Tell employees what is collected, why, how long it is kept, who
   can access it, and how to exercise their rights.
3. **Consent records.** If consent is relied on, record it and provide an
   alternative attendance method where the law requires one.
4. **Data minimisation.** Store only the 100×100 crop, not source photos or
   video. Do not add frame persistence.
5. **Access control.** Restrict `Emp_Registation` and `Face_Scan_Log` to the
   application account and authorised HR. Database backups contain biometric
   data and must be protected.
6. **Encryption.** Templates are currently stored unencrypted at the database
   level. Use Transparent Data Encryption and encrypted backups, or add
   application-level encryption in a separate change.
7. **Retention and deletion.** Define retention for templates and scan logs.
   When an employee leaves, delete their `Emp_Registation` rows and, if it is
   not needed for payroll audit, their `Face_Scan_Log` rows. `Attendance` is
   normally retained per payroll/statutory rules.
8. **Rights requests.** Be able to export and delete an employee's biometric
   templates and scan metadata on request.
9. **Breach response.** A database compromise includes biometric data; follow
   the applicable breach-notification timelines.
10. **Cross-border transfer.** If the SQL Server or backups are off-shored,
    confirm the transfer mechanism.

---

## 3. Retention recommendations (to be agreed)

| Data | Suggested retention | Notes |
|------|---------------------|-------|
| `Emp_Registation` templates | while employed + short grace period | delete on exit unless policy requires otherwise |
| `Face_Scan_Log` | 90 days (configurable) | supports calibration and security review |
| `Attendance` | per payroll/statutory policy | not a biometric dataset per se, but linked |

Schedule a job (outside this application) to delete expired `Face_Scan_Log`
rows in batches.

---

## 4. Security dependencies

The compliance posture depends on the controls in
[SECURITY.md](SECURITY.md): least-privilege SQL login, HTTPS, restricted file
permissions on `App_Data`, and protection of database backups. The current
`sa` connection string and plaintext `Users.Password` are **not acceptable** for
production and are called out for the owner.
