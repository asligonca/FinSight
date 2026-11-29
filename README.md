# FinSight

Gelir ve giderleri takip etmek, harcamaları analiz etmek ve gelecek ayın bütçesini tahmin etmek için tasarlanan kişisel finans web uygulaması.

> **Durum:** Planlama aşamasında.

## Planlanan Özellikler

- Gelir ve gider yönetimi
- Harcama kategorileri
- Aylık bütçe oluşturma
- Geçmiş verilere dayalı bütçe tahmini
- Grafiklerle analiz ve raporlama
- Google ile giriş ve JWT tabanlı kimlik doğrulama

## Mimari

**Modular Monolith + Layered Architecture:** Uygulama tek parça olarak deploy edilecek, iş alanları ise ayrı modüllere bölünecek. Her modülün **kendi içinde katmanlı mimari** kullanılacak. Tüm modüller ortak bir PostgreSQL veritabanını paylaşacak.

```text
Modül
├── Controller   → HTTP isteklerini karşılar
├── Service      → İş kurallarını yürütür
└── Repository   → Veritabanı erişimini sağlar
```

İstek akışı: **Controller → Service → Repository → PostgreSQL**

| Modül | Sorumluluk |
|---|---|
| Auth | Kimlik doğrulama, JWT ve Google ile giriş |
| User | Profil ve hesap yönetimi |
| Transaction | Gelir ve gider işlemleri |
| Category | Kategori yönetimi |
| Budget | Bütçe yönetimi ve tahmini |
| Analytics | Finansal analiz ve raporlama |

## Teknolojiler

| Alan | Teknoloji |
|---|---|
| Backend | C#, ASP.NET Core Web API, Entity Framework Core |
| Frontend | React, TypeScript, Vite |
| Veritabanı | PostgreSQL |
| Kimlik doğrulama | JWT, Google OAuth 2.0 / OpenID Connect |

## Planlanan Proje Yapısı

```text
FinSight/
├── backend/
│   └── src/
│       ├── FinSight.Api/
│       ├── Modules/
│       │   ├── Auth/
│       │   │   ├── Controllers/
│       │   │   ├── Services/
│       │   │   └── Repositories/
│       │   ├── User/           # Aynı katmanlı yapı
│       │   ├── Transaction/    # Aynı katmanlı yapı
│       │   ├── Category/       # Aynı katmanlı yapı
│       │   ├── Budget/         # Aynı katmanlı yapı
│       │   └── Analytics/      # Aynı katmanlı yapı
│       └── Shared/
├── frontend/
│   └── src/
│       ├── components/
│       ├── features/
│       ├── pages/
│       ├── hooks/
│       ├── services/
│       ├── store/
│       └── types/
└── README.md
```