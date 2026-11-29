function autocomplete(inp, foo_selected) {

  var noop = function() {}
  var currentFocus;

  function suggest( word, callback) {
 	const request = new XMLHttpRequest();

 	const url = '/reqmy.aspx?req=test';
 	const params = word;
	 request.open("POST", url, true);
 	request.setRequestHeader("Content-type", "application/x-www-form-urlencoded");
 	request.addEventListener("readystatechange", () => {
 		if (request.readyState === 4 && request.status === 200) {
 			try {
 				var data = JSON.parse(request.responseText);
 			} catch (err) {
 				console.log(err.message + " in " + request.responseText);
 				return;
 			}
 			callback(data);
 		}
 	});

 	request.send(params);
 };

  inp.addEventListener("input", function(ev) {
    var container, item, val = this.value;
    if (!val) {
      closeAllLists();
      return false;
    }
    var self = this;

    function foo_got_arr(arr) {

		console.log(arr)

      closeAllLists();

      var terms =  arr ;

      arr = terms;

	  console.log(terms)

      currentFocus = -1;
      container = document.createElement("DIV");
      container.setAttribute("id", self.id + "autocomplete-list");
      container.setAttribute("class", "autocomplete-items");
      self.parentNode.appendChild(container);
      for (var i = 0; i < arr.length; i++) {

		  console.log(arr[i].hotel_name)

        if (arr[i].hotel_name.substr(0, val.length).toUpperCase() == val.toUpperCase()) {
          item = document.createElement("DIV");

          item.setAttribute("url", arr[i].url_);
          item.innerHTML = "<strong>" + arr[i].hotel_name.substr(0, val.length) + "</strong>" ;
          item.innerHTML += arr[i].hotel_name.substr(val.length)+ '<span class="address">'+arr[i].address+'</span>';
          item.innerHTML += "<input type='hidden' value='" + arr[i].hotel_name +"'>";
          item.addEventListener("click", function(ev) {
            inp.value = this.getElementsByTagName("input")[0].value;
            var url = this.getAttribute("url");
            closeAllLists();
            typeof foo_selected === 'function' && foo_selected(inp.value, url);
            if (url) {
              window.location.href = url;
            }
          });
          container.appendChild(item);
        }
      }
    }

    suggest(val, foo_got_arr)

  });

  function addActive(x) {
    if (!x) {
      return false;
    }
    for (var i = 0; i < x.length; i++) {
      x[i].classList.remove("autocomplete-active");
    }
    if (currentFocus >= x.length) currentFocus = 0;
    if (currentFocus < 0) currentFocus = (x.length - 1);
    x[currentFocus].classList.add("autocomplete-active");

    inp.value = x[currentFocus].innerText;
    caret2End(inp)

  }

  function closeAllLists(elem) {
    var x = document.getElementsByClassName("autocomplete-items");
    for (var i = 0; i < x.length; i++) {
      if (elem != x[i] && elem != inp) {
        x[i].remove();
      }
    }

    window.google = {
      ac: {
        h: noop
      }
    }
  }

  function stripHtml(html) {
    var tmp = document.createElement("DIV");
    tmp.innerHTML = html;
    return tmp.textContent || tmp.innerText || "";
  }

  function caret2End(input) {
    input.blur();
    setTimeout(function() {
      input.focus();
    })
  }

  inp.addEventListener("keydown", function(ev) {
    var x = document.getElementById(this.id + "autocomplete-list");
    if (x) {
      x = x.getElementsByTagName("div");
    }
    if (ev.keyCode == 40) {
      currentFocus++;
      addActive(x);
      ev.preventDefault();
    } else if (ev.keyCode == 38) {
      currentFocus--;
      addActive(x);
      ev.preventDefault();
    } else if (ev.keyCode == 27) {
      closeAllLists();
    } else if (ev.keyCode == 13) {
      closeAllLists();
      typeof foo_selected === 'function' && foo_selected(inp.value);

    }
  });

  document.addEventListener("click", function(ev) {
    closeAllLists(ev.target);
  });
}

autocomplete(input, function(value, url) {})
