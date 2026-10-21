using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using PlateDelivery.Core.Convertors;
using PlateDelivery.Core.Models.ServiceCodings;
using PlateDelivery.Core.Models.TopYarTmps;
using PlateDelivery.Core.Services.Documents;
using PlateDelivery.Core.Services.ServiceCodings;
using PlateDelivery.Core.Services.TopYarTmps;
using PlateDelivery.DataLayer.Entities.TopYarTmpAgg;

namespace PlateDelivery.Web.Pages.Leon.TopYarTmps
{
    //[UserRoleChecker]
    //[TestPermissionChecker(new int[] { 1, 10 }, 10)]
    public class GenerateDocumentModel : PageModel
    {
        private readonly ITopYarTmpService _topYarTmpService;
        private readonly IServiceCodingService _serviceCodingService;
        private readonly IDocumentService _documentService;

        public GenerateDocumentModel(ITopYarTmpService topYarTmpService,
            IServiceCodingService serviceCodingService, IDocumentService documentService)
        {
            _topYarTmpService = topYarTmpService;
            _serviceCodingService = serviceCodingService;
            _documentService = documentService;
        }

        [BindProperty]
        public TopYarTmpViewModel TopYarTmpViewModel { get; set; }
        [BindProperty]
        public ServiceCodingsViewModel ServiceCodingsViewModel { get; set; }
        public void OnGet()
        {
            ViewData["Title"] = "ایجاد سند حسابداری";
            ServiceCodingsViewModel = _serviceCodingService.GetServiceCodings();
            TopYarTmpViewModel = _topYarTmpService.GetTopYarTmpsForDocument();
        }

        public IActionResult OnPost()
        {
            ServiceCodingsViewModel = _serviceCodingService.GetServiceCodings();
            TopYarTmpViewModel = _topYarTmpService.GetTopYarTmpsForDocument();

            long MaxOrder = _documentService.GetMaxOrder();
            if (MaxOrder == 0)
                MaxOrder = 0;
            else
                MaxOrder--;

            List<List<TopYarTmp>> partitions = TopYarTmpViewModel.TopYarTmps.partition(30000);
            for (int i = 0; i < partitions.Count; i++)
            {
                List<long> Ids = new();
                var partition = partitions[i];

                foreach (var item in partition)
                {
                    MaxOrder++;
                    //پیدا کردن رکورد کامل سرویس مربوط به تراکنش
                    var serviceCode = ServiceCodingsViewModel.ServiceCodings
                        .Where(s => s.ServiceCode == item.ServiceCode).ToList();
                    if (serviceCode != null)
                    {
                        //بررسی اینکه سرویس مربوط به کدامیک از سه حالت است
                        switch (serviceCode.Count)
                        {
                            case 0:
                                break;


                            case 1:

                                //ثبت سند سه سطری
                                var service = serviceCode.FirstOrDefault();
                                if (service != null)
                                {
                                    if (service.IncludeTax)
                                    {
                                        long order = _documentService.CreateDocument(item, service, MaxOrder);
                                        if (order > 0)
                                            Ids.Add(item.Id);
                                    }

                                    else if (!service.IncludeTax)
                                    {
                                        long order = _documentService.CreateTaxDocument(item, service, MaxOrder);
                                        if (order > 0)
                                            Ids.Add(item.Id);
                                    }
                                }
                                break;


                            case 2:

                                //چک کردن اینکه آیا دو تا رکورد مقدار بولین مالیات 1 دارند
                                var trueTax = serviceCode.Select(s => s.IncludeTax).ToList();
                                if (!trueTax.Contains(false))
                                {
                                    //if True Register document with 5 rows
                                    if (serviceCode.All(s => s.Ratio))
                                    {
                                        var firstService = serviceCode.FirstOrDefault();
                                        var lastService = serviceCode.LastOrDefault();
                                        if ((long.Parse(item.Amount) % long.Parse(firstService.Amount) == 0) ||
                                            (long.Parse(item.Amount) % long.Parse(firstService.OldAmount) == 0))
                                        {
                                            long order = _documentService.CreateDocument(item, firstService, MaxOrder);
                                            if (order > 0)
                                                Ids.Add(item.Id);
                                        }

                                        if ((long.Parse(item.Amount) % long.Parse(lastService.Amount) == 0) ||
                                            (long.Parse(item.Amount) % long.Parse(lastService.OldAmount) == 0))
                                        {
                                            long order = _documentService.CreateDocument(item, lastService, MaxOrder);
                                            if (order > 0)
                                                Ids.Add(item.Id);
                                        }
                                    }
                                    else
                                    {
                                        if(serviceCode.Any(s => s.Amount == item.Amount) || serviceCode.Any(s => s.OldAmount == item.Amount))
                                        {
                                            var selectedService = serviceCode.FirstOrDefault(s => s.Amount == item.Amount || s.OldAmount == item.Amount);
                                            if(selectedService != null)
                                            {
                                                long order = _documentService.CreateDocument(item, selectedService, MaxOrder);
                                                if (order > 0)
                                                    Ids.Add(item.Id);
                                            }
                                            
                                        }
                                        else
                                        {
                                            var serviceAmountSum = serviceCode.Sum(s => long.Parse(s.Amount));
                                            var serviceOldAmountSum = serviceCode.Sum(s => long.Parse(s.OldAmount));
                                            if(item.Amount == serviceAmountSum.ToString() || item.Amount == serviceOldAmountSum.ToString())
                                            {
                                                long order = _documentService.CreateDocument(item, serviceCode, MaxOrder);
                                                if (order > 0)
                                                    Ids.Add(item.Id);
                                            }
                                        }
                                    }
                                }

                                //یعنی حداقل یکی از وضعیت مالیات ها صفر است
                                if (trueTax.Contains(false))
                                {
                                    //برای حالتی است که دو تا فیلد های بولین مالیات صفر است
                                    if (serviceCode.Where(s => !s.IncludeTax).Select(s => s.IncludeTax).Count() > 1)
                                    {
                                        var selectedService = serviceCode
                                                .Where(s => s.Amount == item.Amount || s.OldAmount == item.Amount).SingleOrDefault();
                                        if (selectedService != null)
                                        {
                                            if (selectedService.CodeLevel6 != null)
                                            {
                                                long order = _documentService.CreateIncomeDocument(item, selectedService, MaxOrder);
                                                if (order > 0)
                                                    Ids.Add(item.Id);
                                            }

                                            else
                                            {
                                                long order = _documentService.CreateTaxDocument(item, selectedService, MaxOrder);
                                                if (order > 0)
                                                    Ids.Add(item.Id);
                                            }
                                        }
                                        else
                                        {
                                            foreach (var servic in serviceCode)
                                            {
                                                if (servic.CodeLevel6 != null)
                                                {
                                                    long order = _documentService.CreateIncomeDocument(item, servic, MaxOrder);
                                                    if (order > 0)
                                                        Ids.Add(item.Id);
                                                }

                                                else
                                                {
                                                    long order = _documentService.CreateTaxDocument(item, servic, MaxOrder);
                                                    if (order > 0)
                                                        Ids.Add(item.Id);
                                                }
                                            }
                                        }
                                    }
                                    //در این حالت یکی از فیلدهای مالیات صفر است و دیگری 1
                                    else
                                    {
                                        long order = _documentService.CreateTaxDocument(item, serviceCode, MaxOrder);
                                        if (order > 0)
                                            Ids.Add(item.Id);
                                    }
                                }
                                break;

                            //برای حالتی است که خدمت شامل دو رکورد است که فقط باید سند بانک/مالیات بخورد و 
                            //یک رکورد دارد که باید مبلغ مالیات از آن کم شود و سند بانک/درآمد/مالیات بخورد
                            //و در کل یک سند 5 سطری ثبت شود
                            case 3:
                                {
                                    if (serviceCode.Where(s => s.IncludeTax == true).Count() == 1)
                                    {
                                        long ordr = _documentService.CreateTaxTaxIncomeDocument(item, serviceCode, MaxOrder);
                                        if (ordr > 0)
                                            Ids.Add(item.Id);
                                    }

                                    if (serviceCode.Where(s => s.IncludeTax == true).Count() == 2)
                                    {
                                        long ordr = _documentService.CreateTaxIncomeIncomeDocument(item, serviceCode, MaxOrder);
                                        if (ordr > 0)
                                            Ids.Add(item.Id);
                                    }
                                }

                                break;

                            case 4:
                                {
                                    var serviceAmountSum = serviceCode.Sum(s => long.Parse(s.Amount));
                                    var serviceOldAmountSum = serviceCode.Sum(s => long.Parse(s.OldAmount));
                                    var partialService = serviceCode.FirstOrDefault(s => s.CertainId == 2 && !s.IncludeTax);
                                    var reminderServices = serviceCode.Where(s => s.Id != partialService.Id).ToList();

                                    if (serviceCode.Any(s => s.Amount == item.Amount) || serviceCode.Any(s => s.OldAmount == item.Amount))
                                    {
                                        var selectedService = serviceCode.FirstOrDefault(s => s.Amount == item.Amount) ??
                                            serviceCode.FirstOrDefault(s => s.OldAmount == item.Amount);
                                        if (selectedService.CertainId == 2)
                                        {
                                            if (selectedService.CertainId == 2)
                                            {
                                                if (selectedService.IncludeTax)
                                                {
                                                    long ordrr = _documentService.CreateDocument(item, selectedService, MaxOrder);
                                                    if (ordrr > 0)
                                                        Ids.Add(item.Id);
                                                }
                                                else
                                                {
                                                    long ordrr = _documentService.CreateIncomeDocument(item, selectedService, MaxOrder);
                                                    if (ordrr > 0)
                                                        Ids.Add(item.Id);
                                                }
                                            }
                                        }
                                    }

                                    else
                                    {
                                        var incomeServices = serviceCode.Where(s => s.CertainId == 2 && s.IncludeTax == true).ToList();
                                        var bonyadService = serviceCode.FirstOrDefault(s => s.CertainId == 5);
                                        if (incomeServices.Count == 2 && bonyadService != null)
                                        {
                                            // برای حالتی که یک رکورد دیون داشته باشیم و رکورد بعدی جمع 3 آیتم باقیمانده سرویس باشد
                                            if ((serviceAmountSum - long.Parse(incomeServices.First().Amount)) == long.Parse(item.Amount) ||
                                               (serviceAmountSum - long.Parse(incomeServices.First().Amount)) == long.Parse(item.Amount))
                                            {
                                                var remindingService = serviceCode.Where(s => s.Id != incomeServices.First().Id).ToList();
                                                long ordr = _documentService.CreateTaxDocument(item, remindingService, MaxOrder);
                                                if (ordr > 0)
                                                    Ids.Add(item.Id);
                                            }

                                            // برای حالتی که یک رکورد دیون داشته باشیم و رکورد بعدی جمع 3 آیتم باقیمانده سرویس باشد
                                            if ((serviceAmountSum - long.Parse(incomeServices.Last().Amount)) == long.Parse(item.Amount) ||
                                                (serviceAmountSum - long.Parse(incomeServices.Last().Amount)) == long.Parse(item.Amount))
                                            {
                                                var remindingService = serviceCode.Where(s => s.Id != incomeServices.Last().Id).ToList();
                                                long ordr = _documentService.CreateTaxDocument(item, remindingService, MaxOrder);
                                                if (ordr > 0)
                                                    Ids.Add(item.Id);
                                            }

                                            //برای حالتی است که 3 رکورد ورودی داریم و کد بستانگاران بنیاد با درآمد جمع شده باشد
                                            if ((long.Parse(bonyadService.Amount) + long.Parse(incomeServices.First().Amount)) == long.Parse(item.Amount) ||
                                               (long.Parse(bonyadService.OldAmount) + long.Parse(incomeServices.First().OldAmount)) == long.Parse(item.Amount))
                                            {
                                                var remindingService = reminderServices.Where(s => s.Id != incomeServices.Last().Id).ToList();
                                                long ordr = _documentService.CreateTaxDocument(item, remindingService, MaxOrder);
                                                if (ordr > 0)
                                                    Ids.Add(item.Id);
                                            }

                                            //برای حالتی است که 3 رکورد ورودی داریم و کد بستانگاران بنیاد با درآمد جمع شده باشد
                                            if ((long.Parse(bonyadService.Amount) + long.Parse(incomeServices.Last().Amount)) == long.Parse(item.Amount) ||
                                               (long.Parse(bonyadService.OldAmount) + long.Parse(incomeServices.Last().OldAmount)) == long.Parse(item.Amount))
                                            {
                                                var remindingService = reminderServices.Where(s => s.Id != incomeServices.First().Id).ToList();
                                                long ordr = _documentService.CreateTaxDocument(item, remindingService, MaxOrder);
                                                if (ordr > 0)
                                                    Ids.Add(item.Id);
                                            }
                                        }

                                    }

                                    #region OldClaculato
                                    //برای حالتی که مبلغ راهور در دل حساب موسسه باشد
                                    //if (item.Amount == serviceAmountSum.ToString())
                                    //{
                                    //    long ordrr = _documentService.CreateTaxDocument(item, serviceCode, MaxOrder);
                                    //    if (ordrr > 0)
                                    //        Ids.Add(item.Id);
                                    //}

                                    //else if (item.Amount == serviceOldAmountSum.ToString())
                                    //{
                                    //    long srvcOldAmount = 0;
                                    //    foreach (var srvv in reminderServices)
                                    //        srvcOldAmount += long.Parse(srvv.Amount);
                                    //    item.SetAmount(srvcOldAmount.ToString());
                                    //    long ordrr = _documentService.CreateTaxDocument(item, reminderServices, MaxOrder);
                                    //    if (ordrr > 0)
                                    //        Ids.Add(item.Id);
                                    //}

                                    //برای حالتی که مبلغ مربوط به راهور جدا باشد
                                    //else
                                    //{
                                    //    if (item.Amount == partialService.Amount || item.Amount == partialService.OldAmount)
                                    //    {
                                    //        long ordr = _documentService.CreateIncomeDocument(item, partialService, MaxOrder);
                                    //        if (ordr > 0)
                                    //            Ids.Add(item.Id);
                                    //    }

                                    //    long srvcAmount = 0, servcOldAmount = 0;
                                    //    foreach (var srvv in reminderServices)
                                    //    {
                                    //        srvcAmount += long.Parse(srvv.Amount);
                                    //        servcOldAmount += long.Parse(srvv.OldAmount);
                                    //    }
                                    //    if (item.Amount == srvcAmount.ToString() || item.Amount == servcOldAmount.ToString())
                                    //    {
                                    //        long ordr = _documentService.CreateTaxDocument(item, reminderServices, MaxOrder);
                                    //        if (ordr > 0)
                                    //            Ids.Add(item.Id);
                                    //    }
                                    //}
                                    #endregion
                                }

                                break;

                            case 5:
                                {
                                    var serviceAmountSum = serviceCode.Sum(s => long.Parse(s.Amount));
                                    var serviceOldAmountSum = serviceCode.Sum(s => long.Parse(s.OldAmount));
                                    var partialService = serviceCode.FirstOrDefault(s => s.CertainId == 2 && !s.IncludeTax);
                                    var reminderServices = serviceCode.Where(s => s.Id != partialService.Id).ToList();

                                    if (serviceCode.Any(s => s.Amount == item.Amount) || serviceCode.Any(s => s.OldAmount == item.Amount))
                                    {
                                        var selectedService = serviceCode.FirstOrDefault(s => s.Amount == item.Amount) ??
                                            serviceCode.FirstOrDefault(s => s.OldAmount == item.Amount);
                                        if (selectedService.CertainId == 2)
                                        {
                                            if (selectedService.IncludeTax)
                                            {
                                                long ordrr = _documentService.CreateDocument(item, selectedService, MaxOrder);
                                                if (ordrr > 0)
                                                    Ids.Add(item.Id);
                                            }
                                            else
                                            {
                                                long ordrr = _documentService.CreateIncomeDocument(item, selectedService, MaxOrder);
                                                if (ordrr > 0)
                                                    Ids.Add(item.Id);
                                            }
                                        }
                                    }

                                    else
                                    {
                                        var incomeServices = serviceCode.Where(s => s.CertainId == 2 && s.IncludeTax == true).ToList();
                                        var bonyadService = serviceCode.FirstOrDefault(s => s.CertainId == 5);
                                        if (incomeServices.Count >= 2 && bonyadService != null)
                                        {
                                            // === حالت ۱: یک income حذف بشه و مجموع بقیه (بدون بنیاد) با مبلغ آیتم برابر باشه ===
                                            // (این همون حالتی بود که قبلاً فقط برای Count==3 چک می‌کردی)
                                            foreach (var excluded in incomeServices)
                                            {
                                                var remainingSum = serviceAmountSum - long.Parse(excluded.Amount);
                                                var remainingOldSum = serviceOldAmountSum - long.Parse(excluded.OldAmount);

                                                if (remainingSum == long.Parse(item.Amount) || remainingOldSum == long.Parse(item.Amount))
                                                {
                                                    var remindingService = serviceCode.Where(s => s.Id != excluded.Id).ToList();
                                                    long ordr = _documentService.CreateTaxDocument(item, remindingService, MaxOrder);
                                                    if (ordr > 0)
                                                        Ids.Add(item.Id);
                                                    break; // بعد از اولین موفقیت، بقیه رو چک نکن
                                                }
                                            }

                                            // === حالت ۲: bonyad + همه income ها منهای یکی == item.Amount ===
                                            // یعنی bonyadService.Amount + (incomeServices.Count - 1) تا income
                                            if (!Ids.Contains(item.Id))
                                            {
                                                var incomeSum = incomeServices.Sum(s => long.Parse(s.Amount));
                                                var incomeOldSum = incomeServices.Sum(s => long.Parse(s.OldAmount));
                                                var bonyadAmount = long.Parse(bonyadService.Amount);
                                                var bonyadOldAmount = long.Parse(bonyadService.OldAmount);

                                                foreach (var excluded in incomeServices)
                                                {
                                                    // جمع bonyad + همه income ها به جز excluded
                                                    var combinedAmount = bonyadAmount + (incomeSum - long.Parse(excluded.Amount));
                                                    var combinedOldAmount = bonyadOldAmount + (incomeOldSum - long.Parse(excluded.OldAmount));

                                                    if (combinedAmount == long.Parse(item.Amount) || combinedOldAmount == long.Parse(item.Amount))
                                                    {
                                                        // bonyad و excluded از سند حذف میشن، بقیه income ها + سایر سرویس‌ها وارد میشن
                                                        var incomeForRemoveService = serviceCode.FirstOrDefault(s => s.CertainId == 2 && !s.IncludeTax);
                                                        var remindingService = serviceCode
                                                            .Where(s => s.Id != excluded.Id && s.Id != incomeForRemoveService.Id)
                                                            .ToList();

                                                        long ordr = _documentService.CreateTaxDocument(item, remindingService, MaxOrder);
                                                        if (ordr > 0)
                                                            Ids.Add(item.Id);
                                                        break;
                                                    }
                                                }
                                            }
                                        }

                                    }

                                    #region OldCalculate
                                    //var serviceAmountSum = serviceCode.Sum(s => long.Parse(s.Amount));
                                    //var serviceOldAmountSum = serviceCode.Sum(s => long.Parse(s.OldAmount));
                                    //var partialService = serviceCode.FirstOrDefault(s => s.CertainId == 2 && !s.IncludeTax);
                                    //var reminderServices = serviceCode.Where(s => s.Id != partialService.Id).ToList();

                                    ////برای حالتی که مبلغ راهور در دل حساب موسسه باشد
                                    //if (item.Amount == serviceAmountSum.ToString())
                                    //{
                                    //    long ordrr = _documentService.CreateTaxDocument(item, serviceCode, MaxOrder);
                                    //    if (ordrr > 0)
                                    //        Ids.Add(item.Id);
                                    //}

                                    //else if (item.Amount == serviceOldAmountSum.ToString())
                                    //{
                                    //    long srvcOldAmount = 0;
                                    //    foreach (var srvv in reminderServices)
                                    //        srvcOldAmount += long.Parse(srvv.Amount);
                                    //    item.SetAmount(srvcOldAmount.ToString());
                                    //    long ordrr = _documentService.CreateTaxDocument(item, reminderServices, MaxOrder);
                                    //    if (ordrr > 0)
                                    //        Ids.Add(item.Id);
                                    //}

                                    ////برای حالتی که مبلغ مربوط به راهور جدا باشد
                                    //else
                                    //{
                                    //    if (item.Amount == partialService.Amount ||
                                    //        item.Amount == partialService.OldAmount)
                                    //    {
                                    //        long ordr = _documentService.CreateIncomeDocument(item, partialService, MaxOrder);
                                    //        if (ordr > 0)
                                    //            Ids.Add(item.Id);
                                    //    }

                                    //    long srvcAmount = 0, servcOldAmount = 0;
                                    //    foreach (var srvv in reminderServices)
                                    //    {
                                    //        srvcAmount += long.Parse(srvv.Amount);
                                    //        servcOldAmount += long.Parse(srvv.OldAmount);
                                    //    }
                                    //    if (item.Amount == srvcAmount.ToString() || item.Amount == servcOldAmount.ToString())
                                    //    {
                                    //        long ordr = _documentService.CreateTaxDocument(item, reminderServices, MaxOrder);
                                    //        if (ordr > 0)
                                    //            Ids.Add(item.Id);
                                    //    }
                                    //}
                                    #endregion

                                }
                                break;

                            case 6:
                                {
                                    #region OldCalculate
                                    //var serviceAmountSum = serviceCode.Sum(s => long.Parse(s.Amount));
                                    //var serviceOldAmountSum = serviceCode.Sum(s => long.Parse(s.OldAmount));
                                    //var partialService = serviceCode.FirstOrDefault(s => s.CertainId == 2 && !s.IncludeTax);
                                    //var reminderServices = serviceCode.Where(s => s.Id != partialService.Id).ToList();

                                    ////برای حالتی که مبلغ راهور در دل حساب موسسه باشد
                                    //if (item.Amount == serviceAmountSum.ToString())
                                    //{
                                    //    long ordrr = _documentService.CreateTaxDocument(item, serviceCode, MaxOrder);
                                    //    if (ordrr > 0)
                                    //        Ids.Add(item.Id);
                                    //}

                                    //else if (item.Amount == serviceOldAmountSum.ToString())
                                    //{
                                    //    long srvcOldAmount = 0;
                                    //    foreach (var srvv in reminderServices)
                                    //        srvcOldAmount += long.Parse(srvv.Amount);
                                    //    item.SetAmount(srvcOldAmount.ToString());
                                    //    long ordrr = _documentService.CreateTaxDocument(item, reminderServices, MaxOrder);
                                    //    if (ordrr > 0)
                                    //        Ids.Add(item.Id);
                                    //}

                                    ////برای حالتی که مبلغ مربوط به راهور جدا باشد
                                    //else
                                    //{
                                    //    if (item.Amount == partialService.Amount ||
                                    //        item.Amount == partialService.OldAmount)
                                    //    {
                                    //        long ordr = _documentService.CreateIncomeDocument(item, partialService, MaxOrder);
                                    //        if (ordr > 0)
                                    //            Ids.Add(item.Id);
                                    //    }

                                    //    long srvcAmount = 0, servcOldAmount = 0;
                                    //    foreach (var srvv in reminderServices)
                                    //    {
                                    //        srvcAmount += long.Parse(srvv.Amount);
                                    //        servcOldAmount += long.Parse(srvv.OldAmount);
                                    //    }
                                    //    if (item.Amount == srvcAmount.ToString() || item.Amount == servcOldAmount.ToString())
                                    //    {
                                    //        long ordr = _documentService.CreateTaxDocument(item, reminderServices, MaxOrder);
                                    //        if (ordr > 0)
                                    //            Ids.Add(item.Id);
                                    //    }
                                    //}
                                    #endregion

                                    var serviceAmountSum = serviceCode.Sum(s => long.Parse(s.Amount));
                                    var serviceOldAmountSum = serviceCode.Sum(s => long.Parse(s.OldAmount));
                                    var partialService = serviceCode.FirstOrDefault(s => s.CertainId == 2 && !s.IncludeTax);
                                    var reminderServices = serviceCode.Where(s => s.Id != partialService.Id).ToList();

                                    if (serviceCode.Any(s => s.Amount == item.Amount) || serviceCode.Any(s => s.OldAmount == item.Amount))
                                    {
                                        var selectedService = serviceCode.FirstOrDefault(s => s.Amount == item.Amount) ??
                                            serviceCode.FirstOrDefault(s => s.OldAmount == item.Amount);
                                        if (selectedService.CertainId == 2)
                                        {
                                            if (selectedService.IncludeTax)
                                            {
                                                long ordrr = _documentService.CreateDocument(item, selectedService, MaxOrder);
                                                if (ordrr > 0)
                                                    Ids.Add(item.Id);
                                            }
                                            else
                                            {
                                                long ordrr = _documentService.CreateIncomeDocument(item, selectedService, MaxOrder);
                                                if (ordrr > 0)
                                                    Ids.Add(item.Id);
                                            }
                                        }
                                    }

                                    else
                                    {
                                        var incomeServices = serviceCode.Where(s => s.CertainId == 2 && s.IncludeTax == true).ToList();
                                        var bonyadService = serviceCode.FirstOrDefault(s => s.CertainId == 5);
                                        if (incomeServices.Count >= 2 && bonyadService != null)
                                        {
                                            // === حالت ۱: یک income حذف بشه و مجموع بقیه (بدون بنیاد) با مبلغ آیتم برابر باشه ===
                                            // (این همون حالتی بود که قبلاً فقط برای Count==3 چک می‌کردی)
                                            foreach (var excluded in incomeServices)
                                            {
                                                var remainingSum = serviceAmountSum - long.Parse(excluded.Amount);
                                                var remainingOldSum = serviceOldAmountSum - long.Parse(excluded.OldAmount);

                                                if (remainingSum == long.Parse(item.Amount) || remainingOldSum == long.Parse(item.Amount))
                                                {
                                                    var remindingService = serviceCode.Where(s => s.Id != excluded.Id).ToList();
                                                    long ordr = _documentService.CreateTaxDocument(item, remindingService, MaxOrder);
                                                    if (ordr > 0)
                                                        Ids.Add(item.Id);
                                                    break; // بعد از اولین موفقیت، بقیه رو چک نکن
                                                }
                                            }

                                            // === حالت ۲: bonyad + همه income ها منهای یکی == item.Amount ===
                                            // یعنی bonyadService.Amount + (incomeServices.Count - 1) تا income
                                            if (!Ids.Contains(item.Id))
                                            {
                                                var incomeSum = incomeServices.Sum(s => long.Parse(s.Amount));
                                                var incomeOldSum = incomeServices.Sum(s => long.Parse(s.OldAmount));
                                                var bonyadAmount = long.Parse(bonyadService.Amount);
                                                var bonyadOldAmount = long.Parse(bonyadService.OldAmount);

                                                foreach (var excluded in incomeServices)
                                                {
                                                    // جمع bonyad + همه income ها به جز excluded
                                                    var combinedAmount = bonyadAmount + (incomeSum - long.Parse(excluded.Amount));
                                                    var combinedOldAmount = bonyadOldAmount + (incomeOldSum - long.Parse(excluded.OldAmount));

                                                    if (combinedAmount == long.Parse(item.Amount) || combinedOldAmount == long.Parse(item.Amount))
                                                    {
                                                        // bonyad و excluded از سند حذف میشن، بقیه income ها + سایر سرویس‌ها وارد میشن
                                                        var incomeForRemoveService = serviceCode.FirstOrDefault(s => s.CertainId == 2 && !s.IncludeTax);
                                                        var remindingService = serviceCode
                                                            .Where(s => s.Id != excluded.Id && s.Id != incomeForRemoveService.Id)
                                                            .ToList();

                                                        long ordr = _documentService.CreateTaxDocument(item, remindingService, MaxOrder);
                                                        if (ordr > 0)
                                                            Ids.Add(item.Id);
                                                        break;
                                                    }
                                                }
                                            }
                                        }

                                    }
                                }
                                break;

                            case 7:
                                {
                                    var serviceAmountSum = serviceCode.Sum(s => long.Parse(s.Amount));
                                    var serviceOldAmountSum = serviceCode.Sum(s => long.Parse(s.OldAmount));
                                    var partialService = serviceCode.FirstOrDefault(s => s.CertainId == 2 && !s.IncludeTax);
                                    var reminderServices = serviceCode.Where(s => s.Id != partialService.Id).ToList();

                                    if (serviceCode.Any(s => s.Amount == item.Amount) || serviceCode.Any(s => s.OldAmount == item.Amount))
                                    {
                                        var selectedService = serviceCode.FirstOrDefault(s => s.Amount == item.Amount) ??
                                            serviceCode.FirstOrDefault(s => s.OldAmount == item.Amount);
                                        if (selectedService.CertainId == 2)
                                        {
                                            if (selectedService.IncludeTax)
                                            {
                                                long ordrr = _documentService.CreateDocument(item, selectedService, MaxOrder);
                                                if (ordrr > 0)
                                                    Ids.Add(item.Id);
                                            }
                                            else
                                            {
                                                long ordrr = _documentService.CreateIncomeDocument(item, selectedService, MaxOrder);
                                                if (ordrr > 0)
                                                    Ids.Add(item.Id);
                                            }
                                        }
                                    }

                                    else
                                    {
                                        var incomeServices = serviceCode.Where(s => s.CertainId == 2 && s.IncludeTax == true).ToList();
                                        var bonyadService = serviceCode.FirstOrDefault(s => s.CertainId == 5);
                                        if (incomeServices.Count >= 2 && bonyadService != null)
                                        {
                                            // === حالت ۱: یک income حذف بشه و مجموع بقیه (بدون بنیاد) با مبلغ آیتم برابر باشه ===
                                            // (این همون حالتی بود که قبلاً فقط برای Count==3 چک می‌کردی)
                                            foreach (var excluded in incomeServices)
                                            {
                                                var remainingSum = serviceAmountSum - long.Parse(excluded.Amount);
                                                var remainingOldSum = serviceOldAmountSum - long.Parse(excluded.OldAmount);

                                                if (remainingSum == long.Parse(item.Amount) || remainingOldSum == long.Parse(item.Amount))
                                                {
                                                    var remindingService = serviceCode.Where(s => s.Id != excluded.Id).ToList();
                                                    long ordr = _documentService.CreateTaxDocument(item, remindingService, MaxOrder);
                                                    if (ordr > 0)
                                                        Ids.Add(item.Id);
                                                    break; // بعد از اولین موفقیت، بقیه رو چک نکن
                                                }
                                            }

                                            // === حالت ۲: bonyad + همه income ها منهای یکی == item.Amount ===
                                            // یعنی bonyadService.Amount + (incomeServices.Count - 1) تا income
                                            if (!Ids.Contains(item.Id))
                                            {
                                                var incomeSum = incomeServices.Sum(s => long.Parse(s.Amount));
                                                var incomeOldSum = incomeServices.Sum(s => long.Parse(s.OldAmount));
                                                var bonyadAmount = long.Parse(bonyadService.Amount);
                                                var bonyadOldAmount = long.Parse(bonyadService.OldAmount);

                                                foreach (var excluded in incomeServices)
                                                {
                                                    // جمع bonyad + همه income ها به جز excluded
                                                    var combinedAmount = bonyadAmount + (incomeSum - long.Parse(excluded.Amount));
                                                    var combinedOldAmount = bonyadOldAmount + (incomeOldSum - long.Parse(excluded.OldAmount));

                                                    if (combinedAmount == long.Parse(item.Amount) || combinedOldAmount == long.Parse(item.Amount))
                                                    {
                                                        // bonyad و excluded از سند حذف میشن، بقیه income ها + سایر سرویس‌ها وارد میشن
                                                        var incomeForRemoveService = serviceCode.FirstOrDefault(s => s.CertainId == 2 && !s.IncludeTax);
                                                        var remindingService = serviceCode
                                                            .Where(s => s.Id != excluded.Id && s.Id != incomeForRemoveService.Id)
                                                            .ToList();

                                                        long ordr = _documentService.CreateTaxDocument(item, remindingService, MaxOrder);
                                                        if (ordr > 0)
                                                            Ids.Add(item.Id);
                                                        break;
                                                    }
                                                }
                                            }
                                        }

                                    }
                                }
                                break;
                        }
                    }
                }
                _documentService.SaveChanges();
                _topYarTmpService.DeleteTopYarTmp(Ids);
            }

            return RedirectToPage("Index");
        }
    }
}