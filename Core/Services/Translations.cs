namespace JustAnotherHemaClub.Services;

/// <summary>
/// Minimal, dependency-free translation table shared by the MAUI app and the
/// Blazor web app. Keys are short, PascalCase identifiers grouped by feature
/// (e.g. "Nav_Home", "Profile_Language"); values are looked up per
/// <see cref="AppLanguage"/>. This intentionally avoids .resx so the SAME
/// table compiles into both the net9.0 Core project (no platform resource
/// pipeline) and the Blazor Server project without any extra tooling.
///
/// Usage:
///   Translations.T(language, "Nav_Home")      // explicit language
///   Translations.T("Nav_Home")                // current language, using
///                                              // Translations.CurrentLanguage
///
/// Adding a new UI string:
///   1. Pick a key, e.g. "Finance_AddExpense".
///   2. Add an English and Hungarian entry below.
///   3. Reference it via Translations.T("Finance_AddExpense") in markup.
///
/// This is intentionally a living, incrementally-growing table - not every
/// string in the app has been migrated yet. Prefer adding new keys here over
/// hard-coding new user-facing text.
/// </summary>
public static class Translations
{
    /// <summary>
    /// The language to use when <see cref="T(string)"/> is called without an
    /// explicit language. Each platform's composition root (MauiProgram /
    /// Program.cs) should keep this in sync with the active
    /// <see cref="ILanguageService"/>, e.g. by subscribing to its Changed event.
    /// </summary>
    public static AppLanguage CurrentLanguage { get; set; } = AppLanguage.English;

    private static readonly Dictionary<string, (string En, string Hu)> Map = new()
    {
        // --- Navigation ---
        ["Nav_Home"] = ("Home", "Kezdőlap"),
        ["Nav_News"] = ("News", "Hírek"),
        ["Nav_Trainings"] = ("Trainings", "Edzések"),
        ["Nav_Finance"] = ("Finance", "Pénzügyek"),
        ["Nav_Fencers"] = ("Fencers", "Vívók"),
        ["Nav_Statistics"] = ("Statistics", "Statisztika"),
        ["Nav_Tournaments"] = ("Tournaments", "Versenyek"),
        ["Nav_Profile"] = ("My Profile", "Profilom"),
        ["Nav_Logout"] = ("Logout", "Kijelentkezés"),

        // --- Common ---
        ["Common_Save"] = ("Save", "Mentés"),
        ["Common_Cancel"] = ("Cancel", "Mégse"),
        ["Common_Loading"] = ("Loading...", "Betöltés..."),
        ["Common_Version"] = ("Version", "Verzió"),
        ["Common_Clear"] = ("Clear", "Törlés"),

        // --- Profile / Settings ---
        ["Profile_Title"] = ("My Profile", "Profilom"),
        ["Profile_Account"] = ("Account", "Fiók"),
        ["Profile_FullName"] = ("Full name", "Teljes név"),
        ["Profile_Username"] = ("Username", "Felhasználónév"),
        ["Profile_Email"] = ("Email", "E-mail"),
        ["Profile_Settings"] = ("Settings", "Beállítások"),
        ["Profile_AppSettings"] = ("App settings", "Alkalmazás beállítások"),
        ["Profile_Language"] = ("Language", "Nyelv"),
        ["Profile_Statements"] = ("Statements", "Nyilatkozatok"),
        ["Profile_UserSettings"] = ("User settings", "Felhasználói beállítások"),
        ["Profile_Instructor"] = ("Instructor", "Oktató"),
        ["Profile_GdprLabelPrefix"] = ("I have read and agree to the ", "Elolvastam és elfogadom a "),
        ["Profile_GdprLabelLink"] = ("GDPR statement", "GDPR nyilatkozatot"),
        ["Profile_LiabilityLabelPrefix"] = ("I have read and agree to the ", "Elolvastam és elfogadom a "),
        ["Profile_LiabilityLabelLink"] = ("liability statement", "felelősségvállaló nyilatkozatot"),
        ["Profile_EnableNotifications"] = ("Enable normal notifications", "Normál értesítések engedélyezése"),
        ["Profile_EnableInstructorNotifications"] = ("Enable instructor notifications", "Oktatói értesítések engedélyezése"),
        ["Profile_GuestName"] = ("Guest", "Vendég"),
        ["Profile_GuestUsername"] = ("guest", "vendég"),
        ["Profile_SaveFailed"] = ("Save failed: {0}", "Mentés sikertelen: {0}"),
        ["Profile_NeedLoginToSave"] = ("You need to be logged in to save your profile.", "Be kell jelentkezned a profilod mentéséhez."),
        ["Profile_NameSaved"] = ("Name saved.", "Név elmentve."),
        ["Profile_GuestTitle"] = ("You are browsing as a guest", "Vendégként böngészel"),
        ["Profile_GuestNote"] = ("Log in to view and edit your fencer profile.", "Jelentkezz be a vívóprofilod megtekintéséhez és szerkesztéséhez."),
        ["Profile_Saved"] = ("Saved.", "Mentve."),
        ["Profile_OpenHemaRatings"] = ("Open HEMA Ratings profile", "HEMA Ratings profil megnyitása"),
        ["Profile_GdprLabel"] = ("I have read and agree to the GDPR statement.", "Elolvastam és elfogadom a GDPR nyilatkozatot."),
        ["Profile_LiabilityLabel"] = ("I have read and agree to the liability statement.", "Elolvastam és elfogadom a felelősségvállaló nyilatkozatot."),
        ["Profile_StudentLabel"] = ("I am a student (pays 60% of every fee).", "Diák vagyok (minden díj 60%-át fizetem)."),
        ["Profile_HemaRatingsProfile"] = ("HEMA Ratings profile", "HEMA Ratings profil"),
        ["Profile_HemaRatingsNote"] = ("Paste your HEMA Ratings fighter id.", "Illeszd be a HEMA Ratings versenyző azonosítódat."),
        ["Profile_NotSignedIn"] = ("Not signed in.", "Nincs bejelentkezve."),
        ["Profile_StudentPercent"] = ("Student - 60%", "Diák - 60%"),
        ["Profile_Active"] = ("Active", "Aktív"),

        // --- Statistics page ---
        ["Stats_Title"] = ("Statistics", "Statisztika"),
        ["Stats_MonthlyBreakdown"] = ("Monthly breakdown", "Havi bontás"),
        ["Stats_NoSessions"] = ("No sessions recorded yet.", "Még nincs rögzített edzés."),
        ["Stats_BestAttendanceRecent"] = ("Best attendance - last 3 months", "Legjobb jelenlét - elmúlt 3 hónap"),
        ["Stats_BestAttendanceAllTime"] = ("Best attendance - all time", "Legjobb jelenlét - összesen"),
        ["Stats_Top5InstructorsExcluded"] = ("Top 5 - Instructors excluded", "Top 5 - Oktatók nélkül"),
        ["Stats_NoAttendanceWindow"] = ("No attendance recorded in this window.", "Ebben az időszakban nincs rögzített jelenlét."),
        ["Stats_MostLessonsGiven"] = ("Most 1 on 1 lessons given", "Legtöbb egyéni óra tartva"),
        ["Stats_AcceptedInstructorsOnly"] = ("Accepted lessons - Instructors only", "Elfogadott órák - csak oktatók"),
        ["Stats_MostLessonsReceived"] = ("Most 1 on 1 lessons received", "Legtöbb egyéni óra kapva"),
        ["Stats_AcceptedOnly"] = ("Accepted lessons only", "Csak elfogadott órák"),
        ["Stats_ClubWideCompliance"] = ("Club-wide compliance", "Klubszintű megfelelőség"),
        ["Stats_ComplianceSubtitle"] = ("These cards summarise all active fencers - not just the selected one.", "Ezek a kártyák minden aktív vívót összesítenek - nem csak a kiválasztottat."),
        ["Stats_GdprConsent"] = ("GDPR consent", "GDPR hozzájárulás"),
        ["Stats_LiabilityStatement"] = ("Liability statement", "Felelősségvállaló nyilatkozat"),
        ["Stats_Ok"] = ("OK", "OK"),
        ["Stats_GdprAllSigned"] = ("All active fencers signed the GDPR statement.", "Minden aktív vívó aláírta a GDPR nyilatkozatot."),
        ["Stats_LiabilityAllSigned"] = ("All active fencers signed the liability statement.", "Minden aktív vívó aláírta a felelősségvállaló nyilatkozatot."),
        ["Stats_Session"] = ("session", "edzés"),
        ["Stats_Sessions"] = ("sessions", "edzés"),
        ["Stats_Lesson"] = ("lesson(s)", "óra(k)"),
        ["Stats_Lessons"] = ("lesson(s)", "óra(k)"),
        ["Stats_In"] = ("In", "Be"),
        ["Stats_Out"] = ("Out", "Ki"),
        ["Stats_MissingGdprCount"] = ("fencer(s) missing GDPR consent:", "vívó(k) hiányzó GDPR hozzájárulással:"),
        ["Stats_MissingLiabilityCount"] = ("fencer(s) missing liability statement:", "vívó(k) hiányzó felelősségvállaló nyilatkozattal:"),
        ["Stats_RecentWindow"] = ("From {0} to {1}", "Ettől: {0} eddig: {1}"),

        // --- Days of week (short form, used in weekly schedule rows) ---
        ["Day_Mon"] = ("Mon", "H"),
        ["Day_Tue"] = ("Tue", "K"),
        ["Day_Wed"] = ("Wed", "Sze"),
        ["Day_Thu"] = ("Thu", "Cs"),
        ["Day_Fri"] = ("Fri", "P"),
        ["Day_Sat"] = ("Sat", "Szo"),
        ["Day_Sun"] = ("Sun", "V"),

        // --- Home page ---
        ["Home_Title"] = ("Home", "Kezdőlap"),
        ["Home_News"] = ("News", "Hírek"),
        ["Home_NoNewsYet"] = ("No news yet.", "Még nincs hír."),
        ["Home_PendingResets"] = ("Pending password resets", "Függő jelszó-visszaállítások"),
        ["Home_FencerWaiting"] = ("fencer is waiting for a password reset approval.", "vívó vár jelszó-visszaállítási jóváhagyásra."),
        ["Home_FencersWaiting"] = ("fencers are waiting for a password reset approval.", "vívó vár jelszó-visszaállítási jóváhagyásra."),
        ["Home_ReviewRequests"] = ("Review requests", "Kérelmek átnézése"),
        ["Home_PendingPaymentRequests"] = ("Pending payment requests", "Függő fizetési kérelmek"),
        ["Home_Accept"] = ("Accept", "Elfogad"),
        ["Home_Reject"] = ("Reject", "Elutasít"),
        ["Home_Unknown"] = ("Unknown", "Ismeretlen"),
        ["Home_NextLesson"] = ("Next lesson:", "Következő edzés:"),
        ["Home_Attend"] = ("Attend", "Részt veszek"),
        ["Home_Undo"] = ("Undo", "Visszavonás"),
        ["Home_WeeklyTrainings"] = ("Weekly Trainings", "Heti edzések"),
        ["Home_NoWeeklyTrainings"] = ("No weekly trainings scheduled.", "Nincs tervezett heti edzés."),
        ["Home_PaymentStatus"] = ("Payment status", "Fizetési státusz"),
        ["Home_Paid"] = ("Paid", "Fizetve"),
        ["Home_Owes"] = ("Owes", "Tartozik"),
        ["Home_AskToAcceptPayment"] = ("Ask to accept payment", "Fizetés elfogadásának kérése"),
        ["Home_CustomAmount"] = ("Custom amount (Ft)", "Egyedi összeg (Ft)"),
        ["Home_NoteOptional"] = ("Note (optional)", "Megjegyzés (opcionális)"),
        ["Home_AskCustomAmount"] = ("Ask to accept custom amount", "Egyedi összeg elfogadásának kérése"),
        ["Home_RequestSent"] = ("Request sent! An instructor will review your payment shortly.", "A kérelem elküldve! Egy oktató hamarosan átnézi a befizetésed."),
        ["Home_AboutUs"] = ("About us", "Rólunk"),
        ["Home_AboutUsText"] = ("We're a HEMA (Historical European Martial Arts) club located in Budapest focused on longsword, footwork drills and free sparring.", "Történelmi európai harcművészeti (HEMA) klub vagyunk Budapesten, fókuszban a hosszúkarddal, lábmunka gyakorlatokkal és szabad asszóval."),
        ["Home_FollowOrContact"] = ("Follow or Contact us", "Kövess minket vagy lépj kapcsolatba"),
        ["Home_ClubHemaRatings"] = ("Club HEMA Ratings", "Klub HEMA Ratings"),
        ["Home_TournamentCalendar"] = ("Tournament Calendar", "Verseny naptár"),
        ["Home_Today"] = ("Today", "Ma"),
        ["Home_Tomorrow_Day"] = ("Tomorrow", "Holnap"),
        ["Home_At"] = ("at", "ekkor:"),
        ["Home_DueThisMonth"] = ("Due {0} Ft by the end of this month", "{0} Ft esedékes a hónap végéig"),
        ["Home_DueWithArrears"] = ("Due {0} Ft", "{0} Ft esedékes"),
        ["Home_AllPaidUp"] = ("All payed up", "Minden befizetve"),
        ["Home_NoSessions"] = ("No sessions", "Nincs edzés"),
        ["Home_SessionSingular"] = ("session", "edzés"),
        ["Home_SessionPlural"] = ("sessions", "edzés"),
        ["Home_Student"] = ("student", "diák"),
        ["Home_CoveredByCredit"] = ("covered by credit", "jóváírásból fedezve"),
        ["Home_PaidAmount"] = ("paid", "fizetve"),
        ["Home_Due"] = ("due", "esedékes"),
        ["Home_RequestAmountPrompt"] = ("Enter the amount paid for {0} (Ft):", "Add meg a {0} hónapra fizetett összeget (Ft):"),
        ["Home_Send"] = ("Send", "Küldés"),
        ["Home_RequestSentTitle"] = ("Request sent", "Kérés elküldve"),
        ["Home_RequestSentBody"] = ("Payment request for {0} Ft has been sent.", "A {0} Ft összegű fizetési kérés elküldve."),
        ["Home_RequestFailedTitle"] = ("Request failed", "A kérés sikertelen"),
        ["Home_AlreadyHandledTitle"] = ("Already handled", "Már elbírálva"),
        ["Home_AlreadyHandledBody"] = ("This payment request was already reviewed.", "Ezt a fizetési kérést már elbírálták."),
        ["Home_ReviewFailedTitle"] = ("Review failed", "Az elbírálás sikertelen"),
        ["Home_CustomAmountEllipsis"] = ("Ask to accept custom amount…", "Egyedi összeg elfogadásának kérése…"),
        ["Home_PendingResetWaiting1"] = ("1 fencer is waiting for a password reset approval:", "1 vívó vár jelszó-visszaállítási jóváhagyásra:"),
        ["Home_PendingResetWaitingN"] = ("{0} fencers are waiting for a password reset approval:", "{0} vívó vár jelszó-visszaállítási jóváhagyásra:"),
        ["Home_PendingPasswordResets"] = ("Pending password resets", "Függő jelszó-visszaállítások"),
        ["Home_ReviewRequestsBtn"] = ("Review requests", "Kérelmek átnézése"),
        ["Home_PendingPaymentRequestsTitle"] = ("Pending payment requests", "Függő fizetési kérelmek"),
        ["Home_AcceptBtn"] = ("Accept", "Elfogad"),
        ["Home_RejectBtn"] = ("Reject", "Elutasít"),
        ["Home_For"] = ("For {0}", "Erre: {0}"),
        ["Home_WeeklyTrainingsTitle"] = ("Weekly trainings", "Heti edzések"),
        ["Home_NoWeeklyTrainingsScheduled"] = ("No weekly trainings scheduled.", "Nincs tervezett heti edzés."),
        ["Home_PaymentStatusTitle"] = ("Payment status", "Fizetési státusz"),
        ["Home_OwesAmount"] = ("Owes {0:N0} Ft", "Tartozik {0:N0} Ft"),
        ["Home_PaidGlyph"] = ("✓ Paid", "✓ Fizetve"),
        ["Home_AskToAcceptPaymentTitle"] = ("Ask to accept payment", "Fizetés elfogadásának kérése"),
        ["Home_AboutUsTitle"] = ("About us", "Rólunk"),
        ["Home_FollowOrContactUs"] = ("Follow or Contact us", "Kövess minket vagy lépj kapcsolatba"),
        ["Home_Instagram"] = ("Instagram", "Instagram"),
        ["Home_Facebook"] = ("Facebook", "Facebook"),
        ["Home_Discord"] = ("Discord", "Discord"),
        ["Home_ClubHemaRatingsBtn"] = ("Club HEMA Ratings", "Klub HEMA Ratings"),
        ["Home_TournamentCalendarBtn"] = ("Tournament Calendar", "Verseny naptár"),
        ["Home_MoreInfoComingSoon"] = ("More info coming soon.", "Hamarosan több infó."),

        // --- Tournaments page (list) ---
        ["Tournaments_FilterPlaceholder"] = ("Filter by name...", "Szűrés név szerint..."),
        ["Tournaments_NewTournamentBtn"] = ("+ New Tournament", "+ Új verseny"),
        ["Tournaments_NoTournamentsYet"] = ("No tournaments yet. Tap '+ New Tournament' to create one.", "Még nincs verseny. Koppints a „+ Új verseny” gombra egy létrehozásához."),
        ["Tournaments_LoadingDots"] = ("Loading...", "Betöltés..."),
        ["Tournaments_Unnamed"] = ("(unnamed)", "(névtelen)"),
        ["Tournaments_FencerSingular"] = ("fencer", "vívó"),
        ["Tournaments_FencerPlural"] = ("fencers", "vívó"),

        // --- News page ---
        ["News_Title"] = ("News", "Hírek"),
        ["News_CreateNews"] = ("Create news", "Hír létrehozása"),
        ["News_TitleField"] = ("Title", "Cím"),
        ["News_Body"] = ("Body", "Tartalom"),
        ["News_Publish"] = ("Publish", "Közzététel"),
        ["News_Edit"] = ("Edit", "Szerkesztés"),
        ["News_Delete"] = ("Delete", "Törlés"),
        ["News_NoNews"] = ("No news yet.", "Még nincs hír."),
        ["News_TitlePlaceholder"] = ("News title", "Hír címe"),
        ["News_BodyPlaceholder"] = ("Write announcement...", "Írj közleményt..."),
        ["News_Published"] = ("News published.", "Hír közzétéve."),
        ["News_Updated"] = ("News updated.", "Hír frissítve."),
        ["News_Deleted"] = ("News deleted.", "Hír törölve."),
        ["News_Loading"] = ("Loading…", "Betöltés…"),
        ["News_PostedBy"] = ("Posted by {0}", "Közzétéve: {0}"),
        ["News_InstructorFallback"] = ("Instructor", "Oktató"),
        ["News_FailedToLoad"] = ("Failed to load news: {0}", "Nem sikerült betölteni a híreket: {0}"),
        ["News_TitleBodyRequired"] = ("Title and body are required.", "A cím és a tartalom megadása kötelező."),
        ["News_CouldNotPublish"] = ("Could not publish news: {0}", "Nem sikerült közzétenni a hírt: {0}"),
        ["News_CouldNotUpdate"] = ("Could not update news: {0}", "Nem sikerült frissíteni a hírt: {0}"),
        ["News_CouldNotDelete"] = ("Could not delete news: {0}", "Nem sikerült törölni a hírt: {0}"),

        // --- Weekly trainings (Trainings hub) ---
        ["Weekly_Title"] = ("Weekly Trainings", "Heti edzések"),
        ["Weekly_Trainings"] = ("Trainings", "Edzések"),
        ["Weekly_Lessons"] = ("1-on-1 lessons", "Egyéni órák"),
        ["Weekly_AddRule"] = ("Add weekly training", "Heti edzés hozzáadása"),
        ["Weekly_DayOfWeek"] = ("Day of week", "Hét napja"),
        ["Weekly_StartTime"] = ("Start time", "Kezdési idő"),
        ["Weekly_EndTime"] = ("End time", "Befejezési idő"),
        ["Weekly_Topic"] = ("Topic", "Téma"),
        ["Weekly_StartDate"] = ("Start date", "Kezdő dátum"),
        ["Weekly_HasEndDate"] = ("Has end date", "Van végdátum"),
        ["Weekly_EndDate"] = ("End date", "Végdátum"),
        ["Weekly_Add"] = ("Add", "Hozzáad"),
        ["Weekly_NoRules"] = ("No weekly trainings scheduled.", "Nincs tervezett heti edzés."),

        // --- Fencers page ---
        ["Fencers_Title"] = ("Fencer profiles", "Vívó profilok"),
        ["Fencers_PasswordResetApproved"] = ("Password reset approved.", "Jelszó-visszaállítás jóváhagyva."),
        ["Fencers_PasswordResetRejected"] = ("Password reset rejected.", "Jelszó-visszaállítás elutasítva."),
        ["Fencers_RequestAlreadyHandled"] = ("This request was already handled.", "Ezt a kérelmet már elbírálták."),
        ["Fencers_PendingResets"] = ("Pending password resets", "Függő jelszó-visszaállítások"),
        ["Fencers_ApprovingNote"] = ("Approving makes the fencer's requested new password active immediately.", "A jóváhagyás azonnal életbe lépteti a vívó által kért új jelszót."),
        ["Fencers_Requested"] = ("Requested", "Kérve"),
        ["Fencers_Approve"] = ("Approve", "Jóváhagyás"),
        ["Fencers_Reject"] = ("Reject", "Elutasít"),
        ["Fencers_Loading"] = ("Loading", "Betöltés"),
        ["Fencers_FencerLabel"] = ("Fencer:", "Vívó:"),
        ["Fencers_View"] = ("View", "Megtekintés"),
        ["Fencers_Active"] = ("Active", "Aktív"),
        ["Fencers_StudentPercent"] = ("Student - 60%", "Diák - 60%"),
        ["Fencers_Instructor"] = ("Instructor", "Oktató"),
        ["Fencers_Email"] = ("Email", "E-mail"),
        ["Fencers_Username"] = ("Username", "Felhasználónév"),
        ["Fencers_Gdpr"] = ("GDPR", "GDPR"),
        ["Fencers_Liability"] = ("Liability", "Felelősségvállalás"),
        ["Fencers_Payment"] = ("Payment", "Fizetés"),
        ["Fencers_MonthsMissingPayment"] = ("Months with missing payment", "Hónapok hiányzó fizetéssel"),
        ["Fencers_Activity"] = ("Activity", "Tevékenység"),
        ["Fencers_HemaRatings"] = ("HEMA Ratings", "HEMA Ratings"),
        ["Fencers_OpenProfile"] = ("Open profile", "Profil megnyitása"),
        ["Fencers_NotYetAddedByFencer"] = ("Not yet added by Fencer", "A vívó még nem adta meg"),
        ["Fencers_AverageAttendance"] = ("Average attendance", "Átlagos részvétel"),
        ["Fencers_MostInOneMonth"] = ("Most in one month", "Legtöbb egy hónapban"),
        ["Fencers_OneOnOneReceived"] = ("1 on 1 received", "Egyéni óra kapva"),
        ["Fencers_OneOnOneGiven"] = ("1 on 1 given", "Egyéni óra tartva"),
        ["Fencers_ActiveMonths"] = ("Active months", "Aktív hónapok"),
        ["Fencers_RecentTrainings"] = ("Recent trainings", "Legutóbbi edzések"),
        ["Fencers_NoTrainingsYet"] = ("No trainings attended yet.", "Még nincs látogatott edzés."),
        ["Fencers_NoTopic"] = ("(no topic)", "(nincs téma)"),
        ["Fencers_PaymentHistory"] = ("Payment History", "Fizetési előzmények"),
        ["Fencers_NoPaymentsYet"] = ("No payments recorded yet.", "Még nincs rögzített fizetés."),
        ["Fencers_PromoteToInstructor"] = ("Promote to instructor", "Oktatóvá léptetés"),
        ["Fencers_DueThisMonthByEnd"] = ("Due {0} Ft by the end of this month", "{0} Ft esedékes a hónap végéig"),
        ["Fencers_Due"] = ("Due {0} Ft", "{0} Ft esedékes"),
        ["Fencers_AllPaidUp"] = ("All payed up", "Minden befizetve"),
        ["Fencers_PaidUp"] = ("Paid up", "Rendben fizetve"),
        ["Fencers_NotFullyPaid"] = ("Not fully paid", "Nincs teljesen kifizetve"),

        // --- Trainings page ---
        ["Trainings_Title"] = ("Trainings", "Edzések"),
        ["Trainings_Tab_Trainings"] = ("Trainings", "Edzések"),
        ["Trainings_Tab_Weekly"] = ("Weekly", "Heti"),
        ["Trainings_Tab_Lessons"] = ("1 on 1", "Egyéni"),
        ["Trainings_Loading"] = ("Loading…", "Betöltés…"),
        ["Trainings_WeeklyTrainings"] = ("Weekly trainings", "Heti edzések"),
        ["Trainings_NoRecurringTrainings"] = ("No recurring trainings yet.", "Még nincs ismétlődő edzés."),
        ["Trainings_Until"] = ("until {0}", "eddig: {0}"),
        ["Trainings_TopicLabel"] = ("Topic: {0}", "Téma: {0}"),
        ["Trainings_Edit"] = ("Edit", "Szerkesztés"),
        ["Trainings_SaveChanges"] = ("Save changes", "Változtatások mentése"),
        ["Trainings_Delete"] = ("Delete", "Törlés"),
        ["Trainings_AddWeeklyTraining"] = ("Add weekly training", "Heti edzés hozzáadása"),
        ["Trainings_Day"] = ("Day", "Nap"),
        ["Trainings_StartTime"] = ("Start", "Kezdés"),
        ["Trainings_EndTime"] = ("End", "Befejezés"),
        ["Trainings_StartsOn"] = ("Starts on", "Kezdő dátum"),
        ["Trainings_HasEndDate"] = ("Has end date", "Van végdátum"),
        ["Trainings_EndDate"] = ("End date", "Végdátum"),
        ["Trainings_OneOnOneLessons"] = ("1 on 1 lessons", "Egyéni órák"),
        ["Trainings_NoLessons"] = ("No 1 on 1 lessons.", "Nincs egyéni óra."),
        ["Trainings_Pending"] = ("Pending", "Függőben"),
        ["Trainings_Accept"] = ("Accept", "Elfogad"),
        ["Trainings_Reject"] = ("Reject", "Elutasít"),
        ["Trainings_Details"] = ("Details", "Részletek"),
        ["Trainings_Topic"] = ("Topic", "Téma"),
        ["Trainings_NotesHidden"] = ("Notes (hidden from students)", "Jegyzetek (diákok elől rejtve)"),
        ["Trainings_NextIdeaHidden"] = ("Next session idea (hidden from students)", "Következő óra ötlete (diákok elől rejtve)"),
        ["Trainings_Save"] = ("Save", "Mentés"),
        ["Trainings_AddAsInstructorDirect"] = ("Add as instructor (direct)", "Hozzáadás oktatóként (közvetlen)"),
        ["Trainings_Date"] = ("Date", "Dátum"),
        ["Trainings_Time"] = ("Time", "Idő"),
        ["Trainings_Student"] = ("Student", "Diák"),
        ["Trainings_Instructor"] = ("Instructor", "Oktató"),
        ["Trainings_SaveLesson"] = ("Save lesson", "Óra mentése"),
        ["Trainings_RequestLesson"] = ("Request a 1 on 1 lesson", "Egyéni óra kérése"),
        ["Trainings_RequestFromInstructors"] = ("Request from instructor(s)", "Kérés oktató(k)tól"),
        ["Trainings_SendRequest"] = ("Send request", "Kérés küldése"),
        ["Trainings_NoTrainingsYet"] = ("No trainings yet.", "Még nincs edzés."),
        ["Trainings_ShowFencer"] = ("Show fencer:", "Vívó megjelenítése:"),
        ["Trainings_AllFencers"] = ("All fencers", "Minden vívó"),
        ["Trainings_Filter"] = ("Filter", "Szűrés"),
        ["Trainings_TrainingsByMonth"] = ("Trainings by month", "Edzések hónap szerint"),
        ["Trainings_FutureTrainings"] = ("Future trainings", "Jövőbeli edzések"),
        ["Trainings_TodaysTraining"] = ("Today's training", "Mai edzés"),
        ["Trainings_PastTrainings"] = ("Past trainings", "Korábbi edzések"),
        ["Trainings_Attending"] = ("Attending", "Jelentkezve"),
        ["Trainings_Attend"] = ("Attend", "Részt veszek"),
        ["Trainings_Attendees"] = ("Attendees ({0})", "Résztvevők ({0})"),
        ["Trainings_SaveAttendees"] = ("Save attendees", "Résztvevők mentése"),
        ["Trainings_Requested"] = ("Requested ({0})", "Kérve ({0})"),
        ["Trainings_UnknownName"] = ("—", "—"),
        ["Trainings_New"] = ("New", "Új")
    };

    /// <summary>Looks up <paramref name="key"/> for an explicit language.</summary>
    public static string T(AppLanguage language, string key)
    {
        if (!Map.TryGetValue(key, out var entry))
            return key;

        return language == AppLanguage.Hungarian ? entry.Hu : entry.En;
    }

    /// <summary>Looks up <paramref name="key"/> for <see cref="CurrentLanguage"/>.</summary>
    public static string T(string key) => T(CurrentLanguage, key);
}
