document.addEventListener("DOMContentLoaded", function () {

    const floorSelect = document.getElementById("Floor");
    for (let i = 1; i <= 6; i++) {
        const option = document.createElement("option");
        option.value = `Floor ${i}`;
        option.textContent = `Floor ${i}`;
        floorSelect.appendChild(option);
    }

  
    const roomSelect = document.getElementById("Room");
    for (let i = 1; i <= 18; i++) {
        const option = document.createElement("option");
        option.value = `Room ${i}`;
        option.textContent = `Room ${i}`;
        roomSelect.appendChild(option);
    }

   
    const categoryCards = document.querySelectorAll(".category-card");
    const categoryInput = document.getElementById("ReportCategory");
    const categoryError = document.getElementById("categoryError");

    categoryCards.forEach(card => {
        card.addEventListener("click", function () {
            categoryCards.forEach(c => c.classList.remove("active"));
            this.classList.add("active");
            categoryInput.value = this.getAttribute("data-value");
            categoryError.classList.remove("visible");
        });
    });

   
    const itemPills = document.querySelectorAll(".item-pill");
    const equipmentInput = document.getElementById("EquipmentItem");
    const equipmentError = document.getElementById("equipmentError");

    itemPills.forEach(pill => {
        pill.addEventListener("click", function () {
            itemPills.forEach(p => p.classList.remove("active"));
            this.classList.add("active");
            equipmentInput.value = this.getAttribute("data-value");
            equipmentError.classList.remove("visible");
        });
    });


    const form = document.getElementById("incidentReportForm");
    form.addEventListener("submit", function (e) {
        let isValid = true;

        const building = document.getElementById("Building");
        const title = document.getElementById("ProblemTitle");
        const desc = document.getElementById("ProblemDescription");

        const checks = [
            { valid: Boolean(categoryInput.value.trim()), el: categoryError },
            { valid: Boolean(building.value), el: document.getElementById("buildingError") },
            { valid: Boolean(floorSelect.value), el: document.getElementById("floorError") },
            { valid: Boolean(roomSelect.value), el: document.getElementById("roomError") },
            { valid: Boolean(equipmentInput.value.trim()), el: equipmentError },
            { valid: Boolean(title.value.trim()), el: document.getElementById("titleError") },
            { valid: Boolean(desc.value.trim()), el: document.getElementById("descError") }
        ];

        checks.forEach(item => {
            if (!item.valid) {
                item.el.classList.add("visible");
                isValid = false;
            } else {
                item.el.classList.remove("visible");
            }
        });

        if (!isValid) {
            e.preventDefault();
        } else {
           
            e.preventDefault();
            alert(
                "Form validated! Ready for backend submission.\n\n" +
                "Category: " + categoryInput.value + "\n" +
                "Building: " + building.value + "\n" +
                "Floor: " + floorSelect.value + "\n" +
                "Room: " + roomSelect.value + "\n" +
                "Item: " + equipmentInput.value + "\n" +
                "Title: " + title.value
            );
        }
    });

    
    document.getElementById("cancelBtn").addEventListener("click", function () {
        form.reset();
        categoryInput.value = "";
        equipmentInput.value = "";
        categoryCards.forEach(c => c.classList.remove("active"));
        itemPills.forEach(p => p.classList.remove("active"));
        document.querySelectorAll(".error-msg").forEach(err => err.classList.remove("visible"));
    });

  
    document.getElementById("backToDashboardBtn").addEventListener("click", function (e) {
        e.preventDefault();
        alert("Dashboard will be linked later.");
    });
});