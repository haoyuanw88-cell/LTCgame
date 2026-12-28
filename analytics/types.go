package analytics

import "time"

type DashboardAuthParams struct {
	InstitutionID string `query:"institutionId"`
	Cookie        string `header:"Cookie"`
}

type GuestSignInRequest struct {
	InstallationUID string `json:"installationUid" encore:"sensitive"`
	DisplayName     string `json:"displayName"`
}

// GoogleSignInRequest contains the Google ID token produced by the Unity
// desktop login flow. The installation id is used only to convert an existing
// guest player into the Google player on first sign-in, preserving game data.
type GoogleSignInRequest struct {
	GuestSessionToken string `json:"guestSessionToken" encore:"sensitive"`
	ExpectedPlayerID  string `json:"expectedPlayerId"`
	IDToken           string `json:"idToken" encore:"sensitive"`
	Nonce             string `json:"nonce" encore:"sensitive"`
	InstallationUID   string `json:"installationUid" encore:"sensitive"`
	DisplayName       string `json:"displayName"`
}

type PlayerSessionResponse struct {
	PlayerID     string `json:"playerId"`
	PlayerCode   string `json:"playerCode"`
	DisplayName  string `json:"displayName"`
	AccessToken  string `json:"accessToken" encore:"sensitive"`
	ExpiresAtUTC string `json:"expiresAtUtc"`
	IsNewPlayer  bool   `json:"isNewPlayer"`
}

type UpdateProfileParams struct {
	DisplayName    string `json:"displayName"`
	BirthDate      string `json:"birthDate"`
	SexCode        string `json:"sexCode"`
	EducationYears int    `json:"educationYears"`
}

type PlayerProfile struct {
	PlayerID       string `json:"playerId"`
	PlayerCode     string `json:"playerCode"`
	DisplayName    string `json:"displayName"`
	BirthDate      string `json:"birthDate"`
	SexCode        string `json:"sexCode"`
	EducationYears int    `json:"educationYears"`
}

type TrialRequest struct {
	StimulusJSON     string `json:"stimulusJson"`
	TrialIndex       int    `json:"trialIndex"`
	TrialType        string `json:"trialType"`
	EventCode        string `json:"eventCode"`
	OutcomeCode      string `json:"outcomeCode"`
	ExpectedResponse string `json:"expectedResponse"`
	ActualResponse   string `json:"actualResponse"`
	ReactionTimeMS   int    `json:"reactionTimeMs"`
}

type MetricRequest struct {
	CalculationVersion string  `json:"calculationVersion"`
	MetricCode         string  `json:"metricCode"`
	Value              float64 `json:"value"`
	DomainCode         string  `json:"domainCode"`
	QualityFlag        string  `json:"qualityFlag"`
}

type AssessmentRequest struct {
	TaskVersion      string          `json:"taskVersion"`
	Mode             string          `json:"mode"`
	SessionID        string          `json:"sessionId"`
	SessionToken     string          `json:"sessionToken"`
	GameCode         string          `json:"gameCode"`
	StartedAtUTC     time.Time       `json:"startedAtUtc"`
	EndedAtUTC       time.Time       `json:"endedAtUtc"`
	CompletionStatus string          `json:"completionStatus"`
	Trials           []TrialRequest  `json:"trials"`
	Metrics          []MetricRequest `json:"metrics"`
}

type StartAssessmentRequest struct {
	GameCode string `json:"gameCode"`
}

type StartAssessmentResponse struct {
	SessionID    string `json:"sessionId"`
	SessionToken string `json:"sessionToken"`
	ExpiresAtUTC string `json:"expiresAtUtc"`
}

type AssessmentResponse struct {
	SessionID     string `json:"sessionId"`
	Stored        bool   `json:"stored"`
	Created       bool   `json:"created"`
	TrialCount    int    `json:"trialCount"`
	MetricCount   int    `json:"metricCount"`
	RewardCoins   int    `json:"rewardCoins"`
	WalletBalance int    `json:"walletBalance"`
}

type WalletResponse struct {
	PlayerID     string `json:"playerId"`
	Balance      int    `json:"balance"`
	DailyClaimed bool   `json:"dailyClaimed"`
}

type DailyRewardResponse struct {
	Claimed bool `json:"claimed"`
	Reward  int  `json:"reward"`
	Balance int  `json:"balance"`
}

type PurchaseRequest struct {
	OperationID string `json:"operationId"`
	ItemCode    string `json:"itemCode"`
	Quantity    int    `json:"quantity"`
}

type PurchaseResponse struct {
	TransactionID string `json:"transactionId"`
	ItemCode      string `json:"itemCode"`
	ItemQuantity  int    `json:"itemQuantity"`
	Spent         int    `json:"spent"`
	Balance       int    `json:"balance"`
	Created       bool   `json:"created"`
}

type HeartbeatResponse struct {
	PlayerID  string `json:"playerId"`
	SeenAtUTC string `json:"seenAtUtc"`
}

type DomainAverage struct {
	Domain       string  `json:"domain"`
	Label        string  `json:"label"`
	AverageScore float64 `json:"averageScore"`
	RecordCount  int     `json:"recordCount"`
	Trend        string  `json:"trend"`
	Status       string  `json:"status"`
	HasInvalid   bool    `json:"hasInvalid"`
}

type AgeGroupAverage struct {
	AgeGroup     string  `json:"ageGroup"`
	Label        string  `json:"label"`
	AverageScore float64 `json:"averageScore"`
	RecordCount  int     `json:"recordCount"`
	Status       string  `json:"status"`
}

type AgeGroupDomainAverages struct {
	AgeGroup       string          `json:"ageGroup"`
	Label          string          `json:"label"`
	DomainAverages []DomainAverage `json:"domainAverages"`
}

type AdminPlayerLookupParams struct {
	InstitutionID string `query:"institutionId"`
	PlayerID      string `query:"playerId"`
	Cookie        string `header:"Cookie"`
}

type AdminPlayerIDsResponse struct {
	GeneratedAtUTC string   `json:"generatedAtUtc"`
	PlayerIDs      []string `json:"playerIds"`
}

type AdminPlayerSummary struct {
	ChallengeRuns  int                      `json:"challengeRuns"`
	ChallengeBest  int                      `json:"challengeBestScore"`
	PlayerID       string                   `json:"playerId"`
	Age            int                      `json:"age"`
	AgeGroup       string                   `json:"ageGroup"`
	Sex            string                   `json:"sex"`
	EducationYears int                      `json:"educationYears"`
	WalletBalance  int                      `json:"walletBalance"`
	SessionCount   int                      `json:"sessionCount"`
	AverageScore   float64                  `json:"averageScore"`
	AlertCount     int                      `json:"alertCount"`
	CreatedAt      string                   `json:"createdAt"`
	LastSeenAt     string                   `json:"lastSeenAt"`
	LastPlayedAt   string                   `json:"lastPlayedAt"`
	DomainAverages []DomainAverage          `json:"domainAverages"`
	RecentSessions []DashboardRecentSession `json:"recentSessions"`
}

type CreateAdminUserRequest struct {
	InstitutionID int64  `json:"institutionId"`
	GoogleEmail   string `json:"googleEmail"`
	DisplayName   string `json:"displayName"`
	Role          string `json:"role"`
	Cookie        string `header:"Cookie"`
}

type CreateAdminUserResponse struct {
	Created bool      `json:"created"`
	User    AdminUser `json:"user"`
}

type AdminUser struct {
	InstitutionID   int64  `json:"institutionId"`
	InstitutionName string `json:"institutionName"`
	ID              int64  `json:"id"`
	GoogleEmail     string `json:"googleEmail"`
	DisplayName     string `json:"displayName"`
	Role            string `json:"role"`
	RoleLabel       string `json:"roleLabel"`
	Active          bool   `json:"active"`
	Status          string `json:"status"`
	CreatedAt       string `json:"createdAt"`
	UpdatedAt       string `json:"updatedAt"`
}

type AdminAuditLog struct {
	ID          int64  `json:"id"`
	Action      string `json:"action"`
	ActionLabel string `json:"actionLabel"`
	ActorEmail  string `json:"actorEmail"`
	TargetEmail string `json:"targetEmail"`
	Detail      string `json:"detail"`
	CreatedAt   string `json:"createdAt"`
}

type AdminAccessResponse struct {
	GeneratedAtUTC string          `json:"generatedAtUtc"`
	AdminUsers     []AdminUser     `json:"adminUsers"`
	AuditLogs      []AdminAuditLog `json:"auditLogs"`
}

type DashboardTrendPoint struct {
	Date     string `json:"date"`
	Sessions int    `json:"sessions"`
	Score    int    `json:"score"`
}

type DashboardTask struct {
	ProcessedAt string `json:"processedAt"`
	SessionID   string `json:"sessionId"`
	PlayerID    string `json:"playerId"`
	Score       int    `json:"score"`
	Notes       string `json:"notes"`
	ID          string `json:"id"`
	Title       string `json:"title"`
	Owner       string `json:"owner"`
	Priority    string `json:"priority"`
	Due         string `json:"due"`
	Status      string `json:"status"`
}

type DashboardGameStatus struct {
	RecentAverage  *float64 `json:"recentAverage"`
	ID             string   `json:"id"`
	Name           string   `json:"name"`
	Domain         string   `json:"domain"`
	Sessions       int      `json:"sessions"`
	CompletionRate int      `json:"completionRate"`
	Status         string   `json:"status"`
	NextAction     string   `json:"nextAction"`
}

type DashboardRecentSession struct {
	PlayerID string `json:"playerId"`
	Game     string `json:"game"`
	Score    int    `json:"score"`
	Duration string `json:"duration"`
	PlayedAt string `json:"playedAt"`
	Status   string `json:"status"`
}

type DashboardOverview struct {
	ChallengeRuns     int                      `json:"challengeRuns"`
	TodayChallenges   int                      `json:"todayChallengeRuns"`
	ResolvedAlerts    int                      `json:"resolvedAlerts"`
	ResolvedTasks     []DashboardTask          `json:"resolvedTasks"`
	OnlineUsers       int                      `json:"onlineUsers"`
	TotalPlayers      int                      `json:"totalPlayers"`
	CompletedSessions int                      `json:"completedSessions"`
	TodaySessions     int                      `json:"todaySessions"`
	ActiveAlerts      int                      `json:"activeAlerts"`
	AverageScore      int                      `json:"averageScore"`
	CompletionRate    float64                  `json:"completionRate"`
	GeneratedAtUTC    string                   `json:"generatedAtUtc"`
	CognitiveAverages []DomainAverage          `json:"cognitiveAverages"`
	AgeGroupAverages  []AgeGroupAverage        `json:"ageGroupAverages"`
	AgeGroupDomains   []AgeGroupDomainAverages `json:"ageGroupDomains"`
	WeeklyTrend       []DashboardTrendPoint    `json:"weeklyTrend"`
	Tasks             []DashboardTask          `json:"tasks"`
	Games             []DashboardGameStatus    `json:"games"`
	RecentSessions    []DashboardRecentSession `json:"recentSessions"`
}
